using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreBrineWheelFrame = Chimera.Core.Physics.GlacierBrineWaterwheelSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="GlacierBrineWaterwheelEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders procedural CW-wound
/// <see cref="ArrayMesh"/> rotating bronze-spoked glacier waterwheels, crystalline rime-ice rim buildup,
/// iron-shod de-icing scrapers, subterranean glacial sluice troughs, frost-mill torque shafts,
/// and animated sub-zero brine sluice streams (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>,
/// multi-octave procedural bump-mapping shaders, <see cref="GeometryInstance3D.ShadowCastingSetting.On"/>,
/// zero BoxMesh/SphereMesh/CylinderMesh), displays per-wheel <see cref="Label3D"/> mechanical telemetry,
/// exposes an F3 debug line, and handles
/// <c>/brinewheel [status|inspect|place|deice|scraper|salinity|load|warm|repair|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum BrineWheelCommandKind : byte
    {
        Place = 0,
        DeIceNode = 1,
        DeIceAll = 2,
        SetScraperNode = 3,
        SetScraperAll = 4,
        SetSalinity = 5,
        SetMillLoad = 6,
        WarmFlushNode = 7,
        WarmFlushAll = 8,
        RepairNode = 9,
        RepairAll = 10,
        Reset = 11
    }

    private readonly record struct BrineWheelCommandRequest(
        BrineWheelCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 FlowDirection,
        float FloatValueA,
        bool BoolFlag,
        GlacierBrineWheelType WheelType);

    private readonly object _brineWheelLock = new();
    private GlacierBrineWaterwheelEngine? _brineWheelEngine;
    private DoubleBufferedSnapshot<GlacierBrineWaterwheelSnapshot>? _brineWheelSnapshotBuffer;
    private readonly ConcurrentQueue<BrineWheelCommandRequest> _pendingBrineWheelRequests = new();
    private bool _brineWheelsInitialized;

    private Node3D? _brineWheelsRoot;
    private ShaderMaterial? _brineWheelMatSluiceStone;
    private ShaderMaterial? _brineWheelMatFrostMillStone;
    private readonly ShaderMaterial?[] _brineWheelBronzeMaterials = new ShaderMaterial?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly ShaderMaterial?[] _brineWheelRimeMaterials = new ShaderMaterial?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly ShaderMaterial?[] _brineWheelStreamMaterials = new ShaderMaterial?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly ShaderMaterial?[] _brineWheelSprayMaterials = new ShaderMaterial?[GlacierBrineWaterwheelEngine.MaxWheels];

    private readonly Node3D?[] _brineWheelNodeRoots = new Node3D?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly Node3D?[] _brineWheelSpinPivots = new Node3D?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _brineWheelSluiceMeshes = new MeshInstance3D?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _brineWheelRotorMeshes = new MeshInstance3D?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _brineWheelRimeMeshes = new MeshInstance3D?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _brineWheelScraperMeshes = new MeshInstance3D?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _brineWheelShaftMeshes = new MeshInstance3D?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _brineWheelMillHousingMeshes = new MeshInstance3D?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _brineWheelStreamMeshes = new MeshInstance3D?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _brineWheelSprayMeshes = new MeshInstance3D?[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly Label3D?[] _brineWheelLabels = new Label3D?[GlacierBrineWaterwheelEngine.MaxWheels];

    private readonly float[] _brineWheelCachedRadius = new float[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly float[] _brineWheelCachedWidth = new float[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly float[] _brineWheelCachedLength = new float[GlacierBrineWaterwheelEngine.MaxWheels];
    private readonly float[] _brineWheelCachedDrop = new float[GlacierBrineWaterwheelEngine.MaxWheels];
    private ulong _lastBrineWheelLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for glacier brine waterwheels.</summary>
    public DoubleBufferedSnapshot<GlacierBrineWaterwheelSnapshot>? GlacierBrineWaterwheelSnapshotBuffer =>
        _brineWheelSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of the glacier brine waterwheel network.</summary>
    public GlacierBrineWaterwheelSnapshot? LatestGlacierBrineWaterwheelSnapshot =>
        _brineWheelSnapshotBuffer?.Current;

    /// <summary>
    /// Initializes the dwarven glacier brine waterwheel network on procedural terrain near the shelter
    /// and publishes the baseline <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void InitializeGlacierBrineWaterwheels()
    {
        SVector3 anchorA = ResolveProceduralBrineWheelAnchor(_shelterCenterPos.X + 10.0f, _shelterCenterPos.Z + 14.0f);
        SVector3 anchorB = ResolveProceduralBrineWheelAnchor(_shelterCenterPos.X + 10.0f, _shelterCenterPos.Z + 20.0f);

        SeedGlacialBrineIntakeVoxels(anchorA);
        SeedGlacialBrineIntakeVoxels(anchorB);

        lock (_brineWheelLock)
        {
            _brineWheelEngine ??= new GlacierBrineWaterwheelEngine();
            _brineWheelEngine.Reset();
            _brineWheelEngine.AttachFluxBus(_causalFluxBus);
            _brineWheelEngine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _brineWheelEngine.RegisterWheel(
                anchorA,
                SVector3.UnitX,
                wheelRadiusMeters: 1.85f,
                paddleWidthMeters: 0.95f,
                sluiceLengthMeters: 6.5f,
                sluiceSlopeDropMeters: 0.85f,
                salinityMassFrac01: 0.19f,
                initialBrineTempK: 266.15f,
                frostMillLoadTorqueNm: 45.0f,
                wheelType: GlacierBrineWheelType.UndershotSluiceWheel,
                deIcerScraperEngaged: true,
                initialRimeIce01: 0.18f);

            _brineWheelEngine.RegisterWheel(
                anchorB,
                SVector3.UnitX,
                wheelRadiusMeters: 2.25f,
                paddleWidthMeters: 1.15f,
                sluiceLengthMeters: 7.5f,
                sluiceSlopeDropMeters: 1.05f,
                salinityMassFrac01: 0.22f,
                initialBrineTempK: 262.15f,
                frostMillLoadTorqueNm: 68.0f,
                wheelType: GlacierBrineWheelType.DeepFrostMillWheel,
                deIcerScraperEngaged: true,
                initialRimeIce01: 0.28f);

            _brineWheelEngine.Step(
                0UL,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _brineWheelSnapshotBuffer = _brineWheelEngine.SnapshotBuffer;
            _brineWheelsInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureBrineWheelVisualRoot();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureBrineWheelVisualRoot).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook: drains queued Command Chat requests, steps
    /// <see cref="GlacierBrineWaterwheelEngine"/> against <see cref="VoxelWorld"/>,
    /// <see cref="DfPressurizedHydrologyEngine"/>, and <see cref="Chimera.Core.Simulation.CausalFluxBus"/>,
    /// and publishes the lock-free <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepGlacierBrineWaterwheelsOnWorker(ulong microTick)
    {
        lock (_brineWheelLock)
        {
            if (!_brineWheelsInitialized || _brineWheelEngine == null)
            {
                InitializeGlacierBrineWaterwheels();
            }

            GlacierBrineWaterwheelEngine engine = _brineWheelEngine!;
            engine.AttachFluxBus(_causalFluxBus);
            engine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            while (_pendingBrineWheelRequests.TryDequeue(out BrineWheelCommandRequest req))
            {
                ApplyBrineWheelCommandLocked(engine, req);
            }

            engine.Step(
                microTick,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _brineWheelSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook: consumes <see cref="DoubleBufferedSnapshot{T}"/> to update
    /// rotating bronze-spoked glacier waterwheels, rime-ice rim buildup, de-icing scrapers,
    /// glacial sluice troughs, frost-mill torque shafts, brine sluice streams, and per-wheel
    /// <see cref="Label3D"/> telemetry.
    /// </summary>
    public void RenderGlacierBrineWaterwheels()
    {
        GlacierBrineWaterwheelSnapshot? snap = _brineWheelSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureBrineWheelVisualRoot();
        if (_brineWheelsRoot == null)
        {
            return;
        }

        bool anyVisible = snap.WheelCount > 0 && !_isPaused;
        _brineWheelsRoot.Visible = anyVisible;
        if (!anyVisible)
        {
            return;
        }

        float simTimeSec = snap.Frame.MicroTickIndex * GlacierBrineWaterwheelEngine.FixedDeltaTime;
        ulong labelBucket = snap.Frame.MicroTickIndex / 15UL;
        bool refreshLabels = _lastBrineWheelLabelRefreshTick == ulong.MaxValue ||
                             _lastBrineWheelLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastBrineWheelLabelRefreshTick = labelBucket;
        }

        for (int i = 0; i < GlacierBrineWaterwheelEngine.MaxWheels; i++)
        {
            bool active = i < snap.WheelCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_brineWheelNodeRoots[i] != null)
                {
                    _brineWheelNodeRoots[i]!.Visible = false;
                }
                continue;
            }

            ref readonly GlacierBrineWaterwheelNode node = ref snap.Nodes[i];
            EnsureBrineWheelSlotVisual(i, in node);

            Node3D nodeRoot = _brineWheelNodeRoots[i]!;
            nodeRoot.Visible = true;
            nodeRoot.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            float yaw = MathF.Atan2(node.FlowDirection.X, node.FlowDirection.Z);
            nodeRoot.Rotation = new GVector3(0.0f, yaw, 0.0f);

            // Rebuild geometry only when wheel or sluice dimensions differ from cached slot geometry (0B steady-state GC)
            if (MathF.Abs(_brineWheelCachedRadius[i] - node.WheelRadiusMeters) > 0.01f ||
                MathF.Abs(_brineWheelCachedWidth[i] - node.PaddleWidthMeters) > 0.01f ||
                MathF.Abs(_brineWheelCachedLength[i] - node.SluiceLengthMeters) > 0.01f ||
                MathF.Abs(_brineWheelCachedDrop[i] - node.SluiceSlopeDropMeters) > 0.01f)
            {
                RebuildBrineWheelSlotMeshes(i, in node);
            }

            float axleZ = node.SluiceLengthMeters * 0.45f;
            float sluiceMidY = -(node.SluiceSlopeDropMeters * 0.45f);
            float axleY = sluiceMidY + node.WheelRadiusMeters;

            // Rotate bronze-spoked waterwheel + rime-ice rim + frost-mill torque shaft around local X axle
            Node3D spinPivot = _brineWheelSpinPivots[i]!;
            spinPivot.Position = new GVector3(0.0f, axleY, axleZ);
            spinPivot.Rotation = new GVector3(-node.WheelAngleRad, 0.0f, 0.0f);

            // Rime-ice rim buildup visibility and thickness scaling
            MeshInstance3D rimeMesh = _brineWheelRimeMeshes[i]!;
            bool showRime = node.RimeIceThickness01 > 0.03f;
            rimeMesh.Visible = showRime;
            if (showRime)
            {
                float rimeRadialScale = 1.0f + (node.RimeIceThickness01 * 0.14f);
                float rimeAxialScale = 0.70f + (node.RimeIceThickness01 * 0.65f);
                rimeMesh.Scale = new GVector3(rimeAxialScale, rimeRadialScale, rimeRadialScale);
            }

            // De-icing scraper blade swings into contact when engaged
            MeshInstance3D scraperMesh = _brineWheelScraperMeshes[i]!;
            scraperMesh.Position = new GVector3(
                0.0f,
                axleY + 0.12f,
                axleZ + node.WheelRadiusMeters + (node.DeIcerScraperEngaged != 0 ? 0.02f : 0.28f));
            scraperMesh.Rotation = new GVector3(node.DeIcerScraperEngaged != 0 ? -0.18f : 0.35f, 0.0f, 0.0f);

            // Frost-mill stone housing offset along +X axle
            MeshInstance3D millHousing = _brineWheelMillHousingMeshes[i]!;
            millHousing.Position = new GVector3((node.PaddleWidthMeters * 0.5f) + 1.15f, axleY, axleZ);

            // Update bronze & rime procedural bump shader uniforms
            ShaderMaterial? bronzeMat = _brineWheelBronzeMaterials[i];
            if (bronzeMat != null)
            {
                bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_rime_01"), node.RimeIceThickness01);
                bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_torque_01"), Math.Clamp(node.BronzeAxleTorqueNm / 1500.0f, 0.0f, 1.0f));
                bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_integrity_01"), node.AxleIntegrity01);
            }

            ShaderMaterial? rimeMat = _brineWheelRimeMaterials[i];
            if (rimeMat != null)
            {
                rimeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                rimeMat.SetShaderParameter(ApparatusUniforms.Get("u_rime_01"), node.RimeIceThickness01);
                rimeMat.SetShaderParameter(ApparatusUniforms.Get("u_slush_01"), node.SlushBlockage01);
            }

            // Animated sub-zero brine sluice stream ribbon
            MeshInstance3D streamMesh = _brineWheelStreamMeshes[i]!;
            bool hasStream = node.SluiceHeadMeters > 0.04f || node.SluiceMassFlowKgPerSec > 0.1f;
            streamMesh.Visible = hasStream;
            if (hasStream)
            {
                float depthScale = Math.Clamp(0.45f + (node.SluiceHeadMeters * 0.85f), 0.45f, 1.80f);
                streamMesh.Scale = new GVector3(1.0f, depthScale, 1.0f);
                ShaderMaterial? streamMat = _brineWheelStreamMaterials[i];
                if (streamMat != null)
                {
                    streamMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                    streamMat.SetShaderParameter(ApparatusUniforms.Get("u_flow_speed"), Math.Clamp(node.SluiceFlowVelocityMps, 0.1f, 8.0f));
                    streamMat.SetShaderParameter(ApparatusUniforms.Get("u_slush_01"), node.SlushBlockage01);
                    streamMat.SetShaderParameter(ApparatusUniforms.Get("u_salinity_01"), node.SalinityMassFrac01 / GlacierBrineWaterwheelEngine.MaxSalinityMassFrac01);
                }
            }

            // Flying shaved rime-ice crystal spray when de-icing scraper actively shears ice
            MeshInstance3D sprayMesh = _brineWheelSprayMeshes[i]!;
            bool showSpray = node.DeIcerScrapeRateKgPerSec > 0.08f;
            sprayMesh.Visible = showSpray;
            if (showSpray)
            {
                sprayMesh.Position = new GVector3(
                    0.0f,
                    axleY - 0.15f,
                    axleZ + node.WheelRadiusMeters + 0.24f);
                float pulse = 1.0f + (0.18f * MathF.Sin((simTimeSec * 12.0f) + node.NodeId));
                float sprayDrive = Math.Clamp(0.45f + (node.DeIcerScrapeRateKgPerSec * 0.03f), 0.45f, 1.65f);
                sprayMesh.Scale = new GVector3(sprayDrive * 0.85f, sprayDrive * pulse, sprayDrive * 0.85f);
                sprayMesh.Rotation = new GVector3(0.0f, simTimeSec * 3.1f, 0.0f);

                ShaderMaterial? sprayMat = _brineWheelSprayMaterials[i];
                if (sprayMat != null)
                {
                    sprayMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                    sprayMat.SetShaderParameter(ApparatusUniforms.Get("u_rime_01"), Math.Max(0.45f, node.RimeIceThickness01));
                    sprayMat.SetShaderParameter(ApparatusUniforms.Get("u_slush_01"), 0.35f);
                }
            }

            if (refreshLabels && _brineWheelLabels[i] != null)
            {
                Label3D label = _brineWheelLabels[i]!;
                label.Position = new GVector3(0.0f, axleY + node.WheelRadiusMeters + 1.15f, axleZ);
                label.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "GLACIER BRINE WHEEL #{0} [{1}]\n" +
                    "RPM={2:F1} | Torque={3:F1} Nm | Mill={4:F0} W\n" +
                    "Brine={5:F1} C (Freeze={6:F1} C, Salt={7:P0}) | Sluice={8:F1} kg/s\n" +
                    "Rime={9:P0} | Scraper={10} | Slush={11:P0} | Axle={12:P0}",
                    node.NodeId,
                    node.Status,
                    node.ShaftRpm,
                    node.BronzeAxleTorqueNm,
                    node.FrostMillPowerWatts,
                    node.BrineTempC,
                    node.BrineFreezePointC,
                    node.SalinityMassFrac01,
                    node.SluiceMassFlowKgPerSec,
                    node.RimeIceThickness01,
                    node.DeIcerScraperEngaged != 0 ? "ON" : "OFF",
                    node.SlushBlockage01,
                    node.AxleIntegrity01);
            }
        }
    }

    /// <summary>
    /// Queues spawning a glacier brine waterwheel at the given world position.
    /// </summary>
    public void SpawnGlacierBrineWaterwheel(
        SVector3 position,
        SVector3 flowDirection,
        GlacierBrineWheelType wheelType = GlacierBrineWheelType.UndershotSluiceWheel,
        float wheelRadiusMeters = GlacierBrineWaterwheelEngine.DefaultWheelRadiusMeters)
    {
        SeedGlacialBrineIntakeVoxels(position);
        _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
            BrineWheelCommandKind.Place,
            0u,
            position,
            flowDirection,
            wheelRadiusMeters,
            true,
            wheelType));
    }

    /// <summary>
    /// Returns a detailed inspection report for a specific glacier brine waterwheel (or summary when 0).
    /// </summary>
    public string InspectGlacierBrineWaterwheel(uint nodeId = 0u)
    {
        GlacierBrineWaterwheelSnapshot? snap = LatestGlacierBrineWaterwheelSnapshot;
        if (snap == null || !snap.Initialized || snap.WheelCount == 0)
        {
            return "Glacier Brine Waterwheels: Offline (no active wheels).";
        }

        if (nodeId == 0u)
        {
            return GetGlacierBrineWaterwheelsDebugLine();
        }

        int count = Math.Min(snap.WheelCount, GlacierBrineWaterwheelEngine.MaxWheels);
        for (int i = 0; i < count; i++)
        {
            ref readonly GlacierBrineWaterwheelNode n = ref snap.Nodes[i];
            if (n.NodeId == nodeId && n.IsActive != 0)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "BrineWheel #{0} [{1}, {2}] Pos=({3:F1},{4:F1},{5:F1}) R={6:F2}m | " +
                    "RPM={7:F1} Torque={8:F1}Nm Mill={9:F0}W (Load={10:F0}Nm) | " +
                    "Brine={11:F1}C Freeze={12:F1}C Salt={13:P0} Sluice={14:F1}kg/s ({15:F2}m/s) | " +
                    "Rime={16:P0} Scraper={17} Slush={18:P0} Axle={19:P0} DeIced={20:F0}kg",
                    n.NodeId,
                    n.Status,
                    n.WheelType,
                    n.Position.X,
                    n.Position.Y,
                    n.Position.Z,
                    n.WheelRadiusMeters,
                    n.ShaftRpm,
                    n.BronzeAxleTorqueNm,
                    n.FrostMillPowerWatts,
                    n.FrostMillLoadTorqueNm,
                    n.BrineTempC,
                    n.BrineFreezePointC,
                    n.SalinityMassFrac01,
                    n.SluiceMassFlowKgPerSec,
                    n.SluiceFlowVelocityMps,
                    n.RimeIceThickness01,
                    n.DeIcerScraperEngaged != 0 ? "ON" : "OFF",
                    n.SlushBlockage01,
                    n.AxleIntegrity01,
                    n.TotalDeIcedMassKg);
            }
        }

        return $"Glacier Brine Waterwheel #{nodeId} not found.";
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetGlacierBrineWaterwheelsDebugLine()
    {
        GlacierBrineWaterwheelSnapshot? snap = LatestGlacierBrineWaterwheelSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Glacier Brine Waterwheels: Offline";
        }

        CoreBrineWheelFrame f = snap.Frame;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Glacier Brine Wheels: {0} (Spin:{1} Rime:{2} DeIce:{3} Slush:{4} Frozen:{5} Strain:{6}) | " +
            "Mill: {7:F0} W | Torque: {8:F1} Nm | RPM: {9:F1} | Brine: {10:F1} C (Frz {11:F1} C) | " +
            "Rime: {12:P0} | Sluice: {13:F1} kg/s [/brinewheel]",
            f.ActiveWheelCount,
            f.SpinningCount,
            f.RimeLadenCount,
            f.DeIcingCount,
            f.SlushChokedCount,
            f.FrozenLockedCount,
            f.AxleStrainedCount,
            f.TotalFrostMillPowerWatts,
            f.TotalBronzeAxleTorqueNm,
            f.MeanShaftRpm,
            SimulationConstants.KelvinToCelsius(f.MeanBrineTempK),
            SimulationConstants.KelvinToCelsius(f.MinBrineFreezePointK),
            f.MeanRimeIce01,
            f.TotalSluiceFlowKgPerSec);
    }

    /// <summary>
    /// Handles <c>/brinewheel [status|inspect|place|deice|scraper|salinity|load|warm|repair|reset]</c>
    /// Command Chat directives for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleGlacierBrineWaterwheelCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/brinewheel" && verb != "brinewheel")
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ff]{GetGlacierBrineWaterwheelsDebugLine()}[/color]");
                return true;

            case "inspect":
            {
                uint inspectId = 0u;
                if (parts.Length >= 3)
                {
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out inspectId);
                }
                _commandChat?.AddLogMessage($"[color=#9be2ff]{InspectGlacierBrineWaterwheel(inspectId)}[/color]");
                return true;
            }

            case "place":
            {
                SVector3 pos = _cameraController != null
                    ? ResolveProceduralBrineWheelAnchor(_cameraController.HeroPosition.X + 3.0f, _cameraController.HeroPosition.Z + 3.0f)
                    : ResolveProceduralBrineWheelAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z + 14.0f);

                GlacierBrineWheelType wheelType = parts.Length >= 3 &&
                    parts[2].Equals("mill", StringComparison.OrdinalIgnoreCase)
                    ? GlacierBrineWheelType.DeepFrostMillWheel
                    : GlacierBrineWheelType.UndershotSluiceWheel;

                float radius = parts.Length >= 4 &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedRadius) &&
                    float.IsFinite(parsedRadius)
                    ? parsedRadius
                    : GlacierBrineWaterwheelEngine.DefaultWheelRadiusMeters;

                SpawnGlacierBrineWaterwheel(pos, SVector3.UnitX, wheelType, radius);
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued Glacier Brine Waterwheel placement ({wheelType}, radius={radius:F2}m).[/color]");
                TriggerAlertBanner("Glacier Brine Wheel Queued", 2.0f, new GColor(0.50f, 0.88f, 1.0f));
                return true;
            }

            case "deice":
            {
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint deiceId) && deiceId > 0u)
                {
                    _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                        BrineWheelCommandKind.DeIceNode, deiceId, SVector3.Zero, SVector3.UnitX, 0.0f, true, GlacierBrineWheelType.UndershotSluiceWheel));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued iron-shod rim de-icing scrape for brine wheel #{deiceId}.[/color]");
                }
                else
                {
                    _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                        BrineWheelCommandKind.DeIceAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, true, GlacierBrineWheelType.UndershotSluiceWheel));
                    _commandChat?.AddLogMessage("[color=#88ff88]Queued rim de-icing scrape across all brine wheels.[/color]");
                }
                return true;
            }

            case "scraper":
            {
                bool engaged = parts.Length < 3 || !parts[2].Equals("off", StringComparison.OrdinalIgnoreCase);
                if (parts.Length >= 4 && uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint scraperId) && scraperId > 0u)
                {
                    _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                        BrineWheelCommandKind.SetScraperNode, scraperId, SVector3.Zero, SVector3.UnitX, 0.0f, engaged, GlacierBrineWheelType.UndershotSluiceWheel));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued de-icing scraper {(engaged ? "ENGAGED" : "DISENGAGED")} for brine wheel #{scraperId}.[/color]");
                }
                else
                {
                    _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                        BrineWheelCommandKind.SetScraperAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, engaged, GlacierBrineWheelType.UndershotSluiceWheel));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued de-icing scrapers {(engaged ? "ENGAGED" : "DISENGAGED")} across all brine wheels.[/color]");
                }
                return true;
            }

            case "salinity":
            {
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint salId) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float salVal))
                {
                    float frac = salVal > 1.0f ? salVal * 0.01f : salVal;
                    _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                        BrineWheelCommandKind.SetSalinity, salId, SVector3.Zero, SVector3.UnitX, frac, false, GlacierBrineWheelType.UndershotSluiceWheel));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued brine salinity {frac:P1} for brine wheel #{salId}.[/color]");
                    return true;
                }
                break;
            }

            case "load":
            {
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint loadId) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float loadNm))
                {
                    _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                        BrineWheelCommandKind.SetMillLoad, loadId, SVector3.Zero, SVector3.UnitX, loadNm, false, GlacierBrineWheelType.UndershotSluiceWheel));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued frost-mill torque load {loadNm:F1} Nm for brine wheel #{loadId}.[/color]");
                    return true;
                }
                break;
            }

            case "warm":
            {
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint warmId) && warmId > 0u)
                {
                    _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                        BrineWheelCommandKind.WarmFlushNode, warmId, SVector3.Zero, SVector3.UnitX, 0.0f, false, GlacierBrineWheelType.UndershotSluiceWheel));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued warm brine flush for wheel #{warmId}.[/color]");
                }
                else
                {
                    _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                        BrineWheelCommandKind.WarmFlushAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, false, GlacierBrineWheelType.UndershotSluiceWheel));
                    _commandChat?.AddLogMessage("[color=#88ff88]Queued warm brine flush across all wheels.[/color]");
                }
                return true;
            }

            case "repair":
            {
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint repId) && repId > 0u)
                {
                    _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                        BrineWheelCommandKind.RepairNode, repId, SVector3.Zero, SVector3.UnitX, 0.0f, false, GlacierBrineWheelType.UndershotSluiceWheel));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued bronze axle repair for brine wheel #{repId}.[/color]");
                }
                else
                {
                    _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                        BrineWheelCommandKind.RepairAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, false, GlacierBrineWheelType.UndershotSluiceWheel));
                    _commandChat?.AddLogMessage("[color=#88ff88]Queued bronze axle repair across all brine wheels.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingBrineWheelRequests.Enqueue(new BrineWheelCommandRequest(
                    BrineWheelCommandKind.Reset, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, false, GlacierBrineWheelType.UndershotSluiceWheel));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued Glacier Brine Waterwheels reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /brinewheel [status|inspect [id]|place [undershot|mill] [radiusM]|deice [id]|scraper [on|off] [id]|salinity <id> <pct>|load <id> <nm>|warm [id]|repair [id]|reset][/color]");
        return true;
    }

    private static void ApplyBrineWheelCommandLocked(GlacierBrineWaterwheelEngine engine, BrineWheelCommandRequest req)
    {
        switch (req.Kind)
        {
            case BrineWheelCommandKind.Place:
                engine.RegisterWheel(
                    req.Position,
                    req.FlowDirection,
                    req.FloatValueA,
                    GlacierBrineWaterwheelEngine.DefaultPaddleWidthMeters,
                    GlacierBrineWaterwheelEngine.DefaultSluiceLengthMeters,
                    GlacierBrineWaterwheelEngine.DefaultSluiceSlopeDropMeters,
                    GlacierBrineWaterwheelEngine.DefaultSalinityMassFrac01,
                    GlacierBrineWaterwheelEngine.AmbientGlacialTempK,
                    GlacierBrineWaterwheelEngine.DefaultFrostMillLoadTorqueNm,
                    req.WheelType,
                    req.BoolFlag);
                break;
            case BrineWheelCommandKind.DeIceNode:
                engine.TryTriggerDeIce(req.NodeId);
                break;
            case BrineWheelCommandKind.DeIceAll:
                engine.DeIceAllWheels();
                break;
            case BrineWheelCommandKind.SetScraperNode:
                engine.TrySetDeIcerScraper(req.NodeId, req.BoolFlag);
                break;
            case BrineWheelCommandKind.SetScraperAll:
                engine.SetAllDeIcerScrapers(req.BoolFlag);
                break;
            case BrineWheelCommandKind.SetSalinity:
                engine.TrySetSalinity(req.NodeId, req.FloatValueA);
                break;
            case BrineWheelCommandKind.SetMillLoad:
                engine.TrySetMillLoad(req.NodeId, req.FloatValueA);
                break;
            case BrineWheelCommandKind.WarmFlushNode:
                engine.TryWarmFlush(req.NodeId);
                break;
            case BrineWheelCommandKind.WarmFlushAll:
                engine.WarmFlushAll();
                break;
            case BrineWheelCommandKind.RepairNode:
                engine.TryRepairAxle(req.NodeId);
                break;
            case BrineWheelCommandKind.RepairAll:
                engine.RepairAllAxles();
                break;
            case BrineWheelCommandKind.Reset:
                engine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralBrineWheelAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void SeedGlacialBrineIntakeVoxels(SVector3 anchor)
    {
        if (_voxelWorld == null)
        {
            return;
        }

        int ix = (int)MathF.Floor(anchor.X);
        int iy = (int)MathF.Floor(anchor.Y);
        int iz = (int)MathF.Floor(anchor.Z);

        // Seed real glacial rock-salt rim and sub-zero brine pool at the sluice head if unobstructed
        CoreVoxel center = _voxelWorld.GetVoxel(ix, iy, iz);
        if (center.IsAir)
        {
            _voxelWorld.SetVoxel(ix, iy, iz, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 266, 0, fluidVolume: 220));
        }

        CoreVoxel saltBank = _voxelWorld.GetVoxel(ix - 1, iy, iz - 1);
        if (saltBank.IsAir)
        {
            _voxelWorld.SetVoxel(ix - 1, iy, iz - 1, CoreVoxel.CreateSolid(MaterialId.RockRockSalt, 264));
        }

        CoreVoxel iceBank = _voxelWorld.GetVoxel(ix - 1, iy, iz + 1);
        if (iceBank.IsAir)
        {
            _voxelWorld.SetVoxel(ix - 1, iy, iz + 1, CoreVoxel.CreateSolid(MaterialId.SolidIce, 262));
        }
    }

    private void EnsureBrineWheelVisualRoot()
    {
        if (!IsInsideTree())
        {
            return;
        }

        if (_brineWheelsRoot == null || !IsInstanceValid(_brineWheelsRoot))
        {
            _brineWheelsRoot = new Node3D { Name = "GlacierBrineWaterwheelsRoot" };
            AddChild(_brineWheelsRoot);
        }

        _brineWheelMatSluiceStone ??= CreateBrineWheelSluiceStoneShaderMaterial();
        _brineWheelMatFrostMillStone ??= CreateBrineWheelSluiceStoneShaderMaterial();
    }

    private void EnsureBrineWheelSlotVisual(int idx, in GlacierBrineWaterwheelNode node)
    {
        if (_brineWheelNodeRoots[idx] != null && IsInstanceValid(_brineWheelNodeRoots[idx]))
        {
            return;
        }

        var slotRoot = new Node3D { Name = $"GlacierBrineWaterwheel_{idx}" };
        _brineWheelsRoot!.AddChild(slotRoot);

        _brineWheelBronzeMaterials[idx] ??= CreateBrineWheelBronzeShaderMaterial();
        _brineWheelRimeMaterials[idx] ??= CreateBrineWheelRimeIceShaderMaterial();
        _brineWheelStreamMaterials[idx] ??= CreateBrineWheelStreamShaderMaterial();
        _brineWheelSprayMaterials[idx] ??= CreateBrineWheelRimeIceShaderMaterial();

        var sluiceMesh = new MeshInstance3D
        {
            Name = "GlacialSluiceTrough",
            MaterialOverride = _brineWheelMatSluiceStone,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(sluiceMesh);

        var spinPivot = new Node3D { Name = "BronzeWheelAxlePivot" };
        slotRoot.AddChild(spinPivot);

        var rotorMesh = new MeshInstance3D
        {
            Name = "BronzeSpokedWaterwheel",
            MaterialOverride = _brineWheelBronzeMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        spinPivot.AddChild(rotorMesh);

        var rimeMesh = new MeshInstance3D
        {
            Name = "RimeIceRimBuildup",
            MaterialOverride = _brineWheelRimeMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        spinPivot.AddChild(rimeMesh);

        var shaftMesh = new MeshInstance3D
        {
            Name = "FrostMillTorqueShaft",
            MaterialOverride = _brineWheelBronzeMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        spinPivot.AddChild(shaftMesh);

        var scraperMesh = new MeshInstance3D
        {
            Name = "IronDeIcingScraper",
            MaterialOverride = _brineWheelBronzeMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(scraperMesh);

        var millHousing = new MeshInstance3D
        {
            Name = "FrostMillStoneHousing",
            MaterialOverride = _brineWheelMatFrostMillStone,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(millHousing);

        var streamMesh = new MeshInstance3D
        {
            Name = "SubZeroBrineStream",
            MaterialOverride = _brineWheelStreamMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Visible = false
        };
        slotRoot.AddChild(streamMesh);

        var sprayMesh = new MeshInstance3D
        {
            Name = "DeIcedRimeCrystalSpray",
            MaterialOverride = _brineWheelSprayMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Visible = false
        };
        slotRoot.AddChild(sprayMesh);

        var label = new Label3D
        {
            Name = $"BrineWheelTelemetry_{idx}",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 22,
            OutlineSize = 4,
            Modulate = new GColor(0.80f, 0.95f, 1.0f)
        };
        slotRoot.AddChild(label);

        _brineWheelNodeRoots[idx] = slotRoot;
        _brineWheelSpinPivots[idx] = spinPivot;
        _brineWheelSluiceMeshes[idx] = sluiceMesh;
        _brineWheelRotorMeshes[idx] = rotorMesh;
        _brineWheelRimeMeshes[idx] = rimeMesh;
        _brineWheelScraperMeshes[idx] = scraperMesh;
        _brineWheelShaftMeshes[idx] = shaftMesh;
        _brineWheelMillHousingMeshes[idx] = millHousing;
        _brineWheelStreamMeshes[idx] = streamMesh;
        _brineWheelSprayMeshes[idx] = sprayMesh;
        _brineWheelLabels[idx] = label;

        RebuildBrineWheelSlotMeshes(idx, in node);
    }

    private void RebuildBrineWheelSlotMeshes(int idx, in GlacierBrineWaterwheelNode node)
    {
        _brineWheelCachedRadius[idx] = node.WheelRadiusMeters;
        _brineWheelCachedWidth[idx] = node.PaddleWidthMeters;
        _brineWheelCachedLength[idx] = node.SluiceLengthMeters;
        _brineWheelCachedDrop[idx] = node.SluiceSlopeDropMeters;

        if (_brineWheelSluiceMeshes[idx] != null)
        {
            _brineWheelSluiceMeshes[idx]!.Mesh = BuildCwGlacialSluiceTroughMesh(
                node.PaddleWidthMeters,
                node.SluiceLengthMeters,
                node.SluiceSlopeDropMeters,
                node.WheelRadiusMeters);
        }

        if (_brineWheelRotorMeshes[idx] != null)
        {
            _brineWheelRotorMeshes[idx]!.Mesh = BuildCwBronzeSpokedWaterwheelMesh(
                node.WheelRadiusMeters,
                node.PaddleWidthMeters);
        }

        if (_brineWheelRimeMeshes[idx] != null)
        {
            _brineWheelRimeMeshes[idx]!.Mesh = BuildCwRimeIceRimMesh(
                node.WheelRadiusMeters,
                node.PaddleWidthMeters);
        }

        if (_brineWheelShaftMeshes[idx] != null)
        {
            _brineWheelShaftMeshes[idx]!.Mesh = BuildCwFrostMillTorqueShaftMesh(
                node.PaddleWidthMeters);
        }

        if (_brineWheelScraperMeshes[idx] != null)
        {
            _brineWheelScraperMeshes[idx]!.Mesh = BuildCwDeIcerScraperBladeMesh(
                node.PaddleWidthMeters);
        }

        if (_brineWheelMillHousingMeshes[idx] != null)
        {
            _brineWheelMillHousingMeshes[idx]!.Mesh = BuildCwFrostMillHousingMesh(
                node.WheelRadiusMeters * 0.55f);
        }

        if (_brineWheelStreamMeshes[idx] != null)
        {
            _brineWheelStreamMeshes[idx]!.Mesh = BuildCwBrineSluiceStreamMesh(
                node.PaddleWidthMeters,
                node.SluiceLengthMeters,
                node.SluiceSlopeDropMeters);
        }

        if (_brineWheelSprayMeshes[idx] != null)
        {
            _brineWheelSprayMeshes[idx]!.Mesh = BuildCwDeIceCrystalSprayMesh(
                node.PaddleWidthMeters * 0.45f,
                0.75f);
        }
    }

}
