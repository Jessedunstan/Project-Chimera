using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreMoonstoneFrame = Chimera.Core.Physics.MoonstoneDewCondenserSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="MoonstoneDewCondenserEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders procedural CW-wound
/// <see cref="ArrayMesh"/> lunar-chill moonstone plate arrays, silver-mesh mist-weave canopies,
/// subterranean stone cistern basins with dynamic water levels, potable dew drip curtains, and
/// overflow spillways (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, multi-octave
/// procedural bump-mapping shaders, <see cref="GeometryInstance3D.ShadowCastingSetting.On"/>,
/// zero BoxMesh/SphereMesh/CylinderMesh), displays per-condenser <see cref="Label3D"/> telemetry,
/// exposes an F3 debug line, and handles
/// <c>/moonstone [status|inspect|place|aperture|chill|drain|defrost|clean|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum MoonstoneCommandKind : byte
    {
        Place = 0,
        SetApertureNode = 1,
        SetApertureAll = 2,
        SetChillNode = 3,
        SetDrainValveNode = 4,
        SetDrainValveAll = 5,
        DrainCisternNode = 6,
        DrainCisternAll = 7,
        DefrostNode = 8,
        DefrostAll = 9,
        CleanWeaveNode = 10,
        CleanWeaveAll = 11,
        Reset = 12
    }

    private readonly record struct MoonstoneCommandRequest(
        MoonstoneCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 DraftDirection,
        float FloatValue,
        bool BoolFlag,
        MoonstoneCondenserKind CondenserKind);

    private readonly object _moonstoneCondenserLock = new();
    private MoonstoneDewCondenserEngine? _moonstoneCondenserEngine;
    private DoubleBufferedSnapshot<MoonstoneDewCondenserSnapshot>? _moonstoneCondenserSnapshotBuffer;
    private readonly ConcurrentQueue<MoonstoneCommandRequest> _pendingMoonstoneRequests = new();
    private bool _moonstoneCondensersInitialized;

    private Node3D? _moonstoneCondensersRoot;
    private ShaderMaterial? _moonstoneMatCisternStone;
    private readonly ShaderMaterial?[] _moonstonePlateMaterials = new ShaderMaterial?[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly ShaderMaterial?[] _moonstoneWeaveMaterials = new ShaderMaterial?[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly ShaderMaterial?[] _moonstoneDewMaterials = new ShaderMaterial?[MoonstoneDewCondenserEngine.MaxCondensers];

    private readonly Node3D?[] _moonstoneNodeRoots = new Node3D?[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly MeshInstance3D?[] _moonstoneCisternMeshes = new MeshInstance3D?[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly MeshInstance3D?[] _moonstonePlateMeshes = new MeshInstance3D?[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly MeshInstance3D?[] _moonstoneWeaveFrameMeshes = new MeshInstance3D?[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly MeshInstance3D?[] _moonstoneWeaveCanopyMeshes = new MeshInstance3D?[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly MeshInstance3D?[] _moonstoneWaterLevelMeshes = new MeshInstance3D?[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly MeshInstance3D?[] _moonstoneDripCurtainMeshes = new MeshInstance3D?[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly MeshInstance3D?[] _moonstoneOverflowMeshes = new MeshInstance3D?[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly Label3D?[] _moonstoneLabels = new Label3D?[MoonstoneDewCondenserEngine.MaxCondensers];

    private readonly float[] _moonstoneCachedPlateArea = new float[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly float[] _moonstoneCachedCisternCap = new float[MoonstoneDewCondenserEngine.MaxCondensers];
    private readonly MoonstoneCondenserKind[] _moonstoneCachedKind = new MoonstoneCondenserKind[MoonstoneDewCondenserEngine.MaxCondensers];
    private ulong _lastMoonstoneLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for moonstone dew condensers.</summary>
    public DoubleBufferedSnapshot<MoonstoneDewCondenserSnapshot>? MoonstoneDewCondenserSnapshotBuffer =>
        _moonstoneCondenserSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of the moonstone dew condenser network.</summary>
    public MoonstoneDewCondenserSnapshot? LatestMoonstoneDewCondenserSnapshot =>
        _moonstoneCondenserSnapshotBuffer?.Current;

    /// <summary>
    /// Initializes the Moonstone Dew Condenser &amp; Silver-Mesh Mist-Weave network on procedural terrain
    /// near the shelter and publishes the baseline <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void InitMoonstoneDewCondensers()
    {
        SVector3 anchorA = ResolveProceduralMoonstoneAnchor(_shelterCenterPos.X - 11.0f, _shelterCenterPos.Z + 12.0f);
        SVector3 anchorB = ResolveProceduralMoonstoneAnchor(_shelterCenterPos.X - 11.0f, _shelterCenterPos.Z + 19.0f);

        SeedMoonstoneCondenserSiteVoxels(anchorA);
        SeedMoonstoneCondenserSiteVoxels(anchorB);

        lock (_moonstoneCondenserLock)
        {
            _moonstoneCondenserEngine ??= new MoonstoneDewCondenserEngine();
            _moonstoneCondenserEngine.Reset();
            _moonstoneCondenserEngine.AttachFluxBus(_causalFluxBus);
            _moonstoneCondenserEngine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _moonstoneCondenserEngine.RegisterCondenser(
                anchorA,
                SVector3.UnitX,
                kind: MoonstoneCondenserKind.MoonstonePlateArray,
                plateAreaM2: 5.40f,
                cisternCapacityLiters: 800.0f,
                weaveAperture01: 0.88f,
                moonstoneChillPower01: 0.82f,
                initialCisternLiters: 140.0f,
                drainValveOpen: false);

            _moonstoneCondenserEngine.RegisterCondenser(
                anchorB,
                SVector3.UnitZ,
                kind: MoonstoneCondenserKind.SilverMistWeaveTower,
                plateAreaM2: 6.80f,
                cisternCapacityLiters: 1200.0f,
                weaveAperture01: 0.92f,
                moonstoneChillPower01: 0.76f,
                initialCisternLiters: 210.0f,
                drainValveOpen: false);

            _moonstoneCondenserEngine.UpdateSimulation(
                0UL,
                MoonstoneDewCondenserEngine.FixedDeltaTime,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _moonstoneCondenserSnapshotBuffer = _moonstoneCondenserEngine.SnapshotBuffer;
            _moonstoneCondensersInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureMoonstoneVisualRoot();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureMoonstoneVisualRoot).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook: drains queued Command Chat requests, steps
    /// <see cref="MoonstoneDewCondenserEngine"/> against <see cref="VoxelWorld"/>,
    /// <see cref="DfPressurizedHydrologyEngine"/>, and <see cref="Chimera.Core.Simulation.CausalFluxBus"/>,
    /// and publishes the lock-free <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepMoonstoneDewCondensersInWorker(ulong microTick)
    {
        lock (_moonstoneCondenserLock)
        {
            if (!_moonstoneCondensersInitialized || _moonstoneCondenserEngine == null)
            {
                InitMoonstoneDewCondensers();
            }

            MoonstoneDewCondenserEngine engine = _moonstoneCondenserEngine!;
            engine.AttachFluxBus(_causalFluxBus);
            engine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            while (_pendingMoonstoneRequests.TryDequeue(out MoonstoneCommandRequest req))
            {
                ApplyMoonstoneCommandLocked(engine, req);
            }

            engine.UpdateSimulation(
                microTick,
                MoonstoneDewCondenserEngine.FixedDeltaTime,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            _moonstoneCondenserSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook: consumes <see cref="DoubleBufferedSnapshot{T}"/> to update
    /// lunar-chill moonstone plates, silver-mesh mist-weave canopies, subterranean cistern water levels,
    /// dew drip curtains, overflow spillways, and per-condenser <see cref="Label3D"/> telemetry.
    /// </summary>
    public void RenderMoonstoneDewCondensers()
    {
        MoonstoneDewCondenserSnapshot? snap = _moonstoneCondenserSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureMoonstoneVisualRoot();
        if (_moonstoneCondensersRoot == null)
        {
            return;
        }

        bool anyVisible = snap.CondenserCount > 0 && !_isPaused;
        _moonstoneCondensersRoot.Visible = anyVisible;
        if (!anyVisible)
        {
            return;
        }

        float simTimeSec = snap.Frame.MicroTickIndex * MoonstoneDewCondenserEngine.FixedDeltaTime;
        ulong labelBucket = snap.Frame.MicroTickIndex / 15UL;
        bool refreshLabels = _lastMoonstoneLabelRefreshTick == ulong.MaxValue ||
                             _lastMoonstoneLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastMoonstoneLabelRefreshTick = labelBucket;
        }

        for (int i = 0; i < MoonstoneDewCondenserEngine.MaxCondensers; i++)
        {
            bool active = i < snap.CondenserCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_moonstoneNodeRoots[i] != null)
                {
                    _moonstoneNodeRoots[i]!.Visible = false;
                }
                continue;
            }

            ref readonly MoonstoneDewCondenserNode node = ref snap.Nodes[i];
            EnsureMoonstoneSlotVisual(i, in node);

            Node3D nodeRoot = _moonstoneNodeRoots[i]!;
            nodeRoot.Visible = true;
            nodeRoot.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            float yaw = MathF.Atan2(node.PrevailingDraftDir.X, node.PrevailingDraftDir.Z);
            nodeRoot.Rotation = new GVector3(0.0f, yaw, 0.0f);

            if (MathF.Abs(_moonstoneCachedPlateArea[i] - node.PlateAreaM2) > 0.05f ||
                MathF.Abs(_moonstoneCachedCisternCap[i] - node.CisternCapacityLiters) > 1.0f ||
                _moonstoneCachedKind[i] != node.Kind)
            {
                RebuildMoonstoneSlotMeshes(i, in node);
            }

            // Silver-mesh mist-weave canopy visually opens/tensions with WeaveAperture01
            MeshInstance3D weaveCanopy = _moonstoneWeaveCanopyMeshes[i]!;
            weaveCanopy.Visible = node.WeaveAperture01 > 0.02f;
            if (weaveCanopy.Visible)
            {
                float apScale = Math.Clamp(0.15f + (0.85f * node.WeaveAperture01), 0.15f, 1.0f);
                weaveCanopy.Scale = new GVector3(apScale, 1.0f, 1.0f);
            }

            // Subterranean cistern water surface rises/falls with CisternFill01
            MeshInstance3D waterLevel = _moonstoneWaterLevelMeshes[i]!;
            waterLevel.Visible = node.CisternFill01 > 0.01f;
            if (waterLevel.Visible)
            {
                float basinLift = -0.38f + (0.58f * node.CisternFill01);
                waterLevel.Position = new GVector3(0.0f, basinLift, 0.0f);
            }

            // Vapor-drip dew curtain visibility & shimmer scale
            MeshInstance3D dripCurtain = _moonstoneDripCurtainMeshes[i]!;
            bool showDrip = node.DripTrickleLitersPerSec > 0.005f;
            dripCurtain.Visible = showDrip;
            if (showDrip)
            {
                float dripDrive = Math.Clamp(0.45f + (node.DripTrickleLitersPerSec * 1.4f), 0.45f, 1.45f);
                dripCurtain.Scale = new GVector3(1.0f, dripDrive, 1.0f);
            }

            // Cistern overflow / sluice-gate outflow plume
            MeshInstance3D overflowMesh = _moonstoneOverflowMeshes[i]!;
            bool showOverflow = node.CisternOverflowLitersPerSec > 0.04f;
            overflowMesh.Visible = showOverflow;
            if (showOverflow)
            {
                float flowScale = Math.Clamp(0.45f + (node.CisternOverflowLitersPerSec * 0.65f), 0.45f, 1.65f);
                overflowMesh.Scale = new GVector3(flowScale, 1.0f, flowScale);
            }

            // Update procedural bump shaders
            ShaderMaterial? plateMat = _moonstonePlateMaterials[i];
            if (plateMat != null)
            {
                plateMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                plateMat.SetShaderParameter(ApparatusUniforms.Get("u_chill_01"), node.MoonstoneChillPower01);
                plateMat.SetShaderParameter(ApparatusUniforms.Get("u_frost_01"), node.FrostAccretion01);
                plateMat.SetShaderParameter(ApparatusUniforms.Get("u_nucleation_01"), Math.Clamp(node.VaporSupersaturation01, 0.0f, 1.0f));
            }

            ShaderMaterial? weaveMat = _moonstoneWeaveMaterials[i];
            if (weaveMat != null)
            {
                weaveMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                weaveMat.SetShaderParameter(ApparatusUniforms.Get("u_humidity_01"), node.CavernHumidity01);
                weaveMat.SetShaderParameter(ApparatusUniforms.Get("u_fouling_01"), Math.Clamp(1.0f - node.WeavePorosity01, 0.0f, 1.0f));
                weaveMat.SetShaderParameter(ApparatusUniforms.Get("u_aperture_01"), node.WeaveAperture01);
            }

            ShaderMaterial? dewMat = _moonstoneDewMaterials[i];
            if (dewMat != null)
            {
                dewMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
                dewMat.SetShaderParameter(ApparatusUniforms.Get("u_trickle_01"), Math.Clamp(node.DripTrickleLitersPerSec * 2.5f, 0.0f, 1.0f));
                dewMat.SetShaderParameter(ApparatusUniforms.Get("u_overflow_01"), Math.Clamp(node.CisternOverflowLitersPerSec * 0.8f, 0.0f, 1.0f));
            }

            if (refreshLabels && _moonstoneLabels[i] != null)
            {
                Label3D label = _moonstoneLabels[i]!;
                float labelY = node.Kind == MoonstoneCondenserKind.SilverMistWeaveTower ? 3.95f : 2.95f;
                label.Position = new GVector3(0.0f, labelY, 0.0f);
                label.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "MOONSTONE CONDENSER #{0} [{1}]\n" +
                    "Cistern={2:F0}/{3:F0} L ({4:P0}) | Trickle={5:F2} L/s | Sluice={6}\n" +
                    "Plate={7:F1} C (DewPt={8:F1} C) | Humidity={9:P0} | Spore={10:P0}\n" +
                    "Weave={11:P0} (Porosity={12:P0}) | Frost={13:P0}",
                    node.NodeId,
                    node.Status,
                    node.CisternVolumeLiters,
                    node.CisternCapacityLiters,
                    node.CisternFill01,
                    node.DripTrickleLitersPerSec,
                    node.CisternDrainValveOpen != 0 ? "OPEN" : "SHUT",
                    node.PlateSurfaceTempC,
                    node.DewPointTempC,
                    node.CavernHumidity01,
                    node.SporeHumidityReserve01,
                    node.WeaveAperture01,
                    node.WeavePorosity01,
                    node.FrostAccretion01);
            }
        }
    }

    /// <summary>
    /// Queues spawning a moonstone dew condenser at the given world position.
    /// </summary>
    public void SpawnMoonstoneDewCondenser(
        SVector3 position,
        SVector3 draftDirection,
        MoonstoneCondenserKind kind = MoonstoneCondenserKind.MoonstonePlateArray,
        float plateAreaM2 = MoonstoneDewCondenserEngine.DefaultPlateAreaM2)
    {
        SeedMoonstoneCondenserSiteVoxels(position);
        _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
            MoonstoneCommandKind.Place,
            0u,
            position,
            draftDirection,
            plateAreaM2,
            false,
            kind));
    }

    /// <summary>
    /// Returns a detailed inspection report for a specific moonstone dew condenser (or summary when 0).
    /// </summary>
    public string InspectMoonstoneDewCondenser(uint nodeId = 0u)
    {
        MoonstoneDewCondenserSnapshot? snap = LatestMoonstoneDewCondenserSnapshot;
        if (snap == null || !snap.Initialized || snap.CondenserCount == 0)
        {
            return "Moonstone Dew Condensers: Offline (no active condensers).";
        }

        if (nodeId == 0u)
        {
            return BuildMoonstoneDewCondensersDebugLine();
        }

        int count = Math.Min(snap.CondenserCount, MoonstoneDewCondenserEngine.MaxCondensers);
        for (int i = 0; i < count; i++)
        {
            ref readonly MoonstoneDewCondenserNode n = ref snap.Nodes[i];
            if (n.NodeId == nodeId && n.IsActive != 0)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "MoonstoneCondenser #{0} [{1}, {2}] Pos=({3:F1},{4:F1},{5:F1}) Area={6:F2}m2 | " +
                    "Cistern={7:F1}/{8:F0}L ({9:P0}) Trickle={10:F3}L/s Overflow={11:F2}L/s | " +
                    "Plate={12:F1}C DewPt={13:F1}C Cavern={14:F1}C RH={15:P0} Spore={16:P0} | " +
                    "Weave={17:P0} Porosity={18:P0} Frost={19:P0} Harvested={20:F1}L",
                    n.NodeId,
                    n.Status,
                    n.Kind,
                    n.Position.X,
                    n.Position.Y,
                    n.Position.Z,
                    n.PlateAreaM2,
                    n.CisternVolumeLiters,
                    n.CisternCapacityLiters,
                    n.CisternFill01,
                    n.DripTrickleLitersPerSec,
                    n.CisternOverflowLitersPerSec,
                    n.PlateSurfaceTempC,
                    n.DewPointTempC,
                    n.AmbientCavernTempC,
                    n.CavernHumidity01,
                    n.SporeHumidityReserve01,
                    n.WeaveAperture01,
                    n.WeavePorosity01,
                    n.FrostAccretion01,
                    n.TotalHarvestedLiters);
            }
        }

        return $"Moonstone Dew Condenser #{nodeId} not found.";
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string BuildMoonstoneDewCondensersDebugLine()
    {
        MoonstoneDewCondenserSnapshot? snap = LatestMoonstoneDewCondenserSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Moonstone Dew Condensers: Offline";
        }

        CoreMoonstoneFrame f = snap.Frame;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Moonstone Dew: {0} (Cond:{1} Trickle:{2} Full:{3} Parch:{4} Frost:{5} Foul:{6}) | " +
            "Cistern: {7:F0}/{8:F0} L ({9:P0}) | Trickle: {10:F2} L/s | " +
            "Plate: {11:F1} C (DewPt {12:F1} C) | RH: {13:P0} | Spore: {14:P0} [/moonstone]",
            f.ActiveCondenserCount,
            f.CondensingCount,
            f.TricklingCount,
            f.CisternFullCount,
            f.SporeParchedCount,
            f.FrostChokedCount,
            f.WeaveFouledCount,
            f.TotalCisternVolumeLiters,
            f.TotalCisternCapacityLiters,
            f.MeanCisternFill01,
            f.TotalDripTrickleLitersPerSec,
            SimulationConstants.KelvinToCelsius(f.MeanPlateTempK),
            SimulationConstants.KelvinToCelsius(f.MeanDewPointTempK),
            f.MeanCavernHumidity01,
            f.MeanSporeReserve01);
    }

    /// <summary>
    /// Handles <c>/moonstone [status|inspect|place|aperture|chill|drain|defrost|clean|reset]</c>
    /// Command Chat directives for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool TryHandleMoonstoneDewCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/moonstone" && verb != "moonstone")
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#a8e8ff]{BuildMoonstoneDewCondensersDebugLine()}[/color]");
                return true;

            case "inspect":
            {
                uint inspectId = 0u;
                if (parts.Length >= 3)
                {
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out inspectId);
                }
                _commandChat?.AddLogMessage($"[color=#c8f0ff]{InspectMoonstoneDewCondenser(inspectId)}[/color]");
                return true;
            }

            case "place":
            {
                SVector3 pos = _cameraController != null
                    ? ResolveProceduralMoonstoneAnchor(_cameraController.HeroPosition.X + 3.0f, _cameraController.HeroPosition.Z + 3.0f)
                    : ResolveProceduralMoonstoneAnchor(_shelterCenterPos.X - 10.0f, _shelterCenterPos.Z + 12.0f);

                MoonstoneCondenserKind kind = parts.Length >= 3 &&
                    parts[2].Equals("tower", StringComparison.OrdinalIgnoreCase)
                    ? MoonstoneCondenserKind.SilverMistWeaveTower
                    : MoonstoneCondenserKind.MoonstonePlateArray;

                float area = parts.Length >= 4 &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedArea) &&
                    float.IsFinite(parsedArea)
                    ? parsedArea
                    : MoonstoneDewCondenserEngine.DefaultPlateAreaM2;

                SpawnMoonstoneDewCondenser(pos, SVector3.UnitX, kind, area);
                _commandChat?.AddLogMessage($"[color=#99ffcc]Queued Moonstone Dew Condenser placement ({kind}, area={area:F2}m2).[/color]");
                TriggerAlertBanner("Moonstone Condenser Queued", 2.0f, new GColor(0.65f, 0.90f, 1.0f));
                return true;
            }

            case "aperture":
            {
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint apId) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float apVal))
                {
                    float frac = apVal > 1.0f ? apVal * 0.01f : apVal;
                    _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                        MoonstoneCommandKind.SetApertureNode, apId, SVector3.Zero, SVector3.UnitX, frac, false, MoonstoneCondenserKind.MoonstonePlateArray));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued mist-weave aperture {Math.Clamp(frac, 0.0f, 1.0f):P0} for condenser #{apId}.[/color]");
                    return true;
                }
                if (parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float allApVal))
                {
                    float frac = allApVal > 1.0f ? allApVal * 0.01f : allApVal;
                    _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                        MoonstoneCommandKind.SetApertureAll, 0u, SVector3.Zero, SVector3.UnitX, frac, false, MoonstoneCondenserKind.MoonstonePlateArray));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued mist-weave aperture {Math.Clamp(frac, 0.0f, 1.0f):P0} across all condensers.[/color]");
                    return true;
                }
                break;
            }

            case "chill":
            {
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint chillId) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float chillVal))
                {
                    float frac = chillVal > 1.0f ? chillVal * 0.01f : chillVal;
                    _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                        MoonstoneCommandKind.SetChillNode, chillId, SVector3.Zero, SVector3.UnitX, frac, false, MoonstoneCondenserKind.MoonstonePlateArray));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued lunar-chill power {Math.Clamp(frac, 0.0f, 1.0f):P0} for condenser #{chillId}.[/color]");
                    return true;
                }
                break;
            }

            case "drain":
            {
                if (parts.Length >= 3 && (parts[2].Equals("on", StringComparison.OrdinalIgnoreCase) || parts[2].Equals("off", StringComparison.OrdinalIgnoreCase)))
                {
                    bool open = parts[2].Equals("on", StringComparison.OrdinalIgnoreCase);
                    if (parts.Length >= 4 && uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint valveId) && valveId > 0u)
                    {
                        _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                            MoonstoneCommandKind.SetDrainValveNode, valveId, SVector3.Zero, SVector3.UnitX, 0.0f, open, MoonstoneCondenserKind.MoonstonePlateArray));
                        _commandChat?.AddLogMessage($"[color=#99ffcc]Queued cistern sluice-gate {(open ? "OPEN" : "SHUT")} for condenser #{valveId}.[/color]");
                    }
                    else
                    {
                        _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                            MoonstoneCommandKind.SetDrainValveAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, open, MoonstoneCondenserKind.MoonstonePlateArray));
                        _commandChat?.AddLogMessage($"[color=#99ffcc]Queued cistern sluice-gates {(open ? "OPEN" : "SHUT")} across all condensers.[/color]");
                    }
                    return true;
                }

                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint drainId) && drainId > 0u)
                {
                    _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                        MoonstoneCommandKind.DrainCisternNode, drainId, SVector3.Zero, SVector3.UnitX, float.MaxValue, false, MoonstoneCondenserKind.MoonstonePlateArray));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued potable cistern flush for condenser #{drainId}.[/color]");
                }
                else
                {
                    _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                        MoonstoneCommandKind.DrainCisternAll, 0u, SVector3.Zero, SVector3.UnitX, float.MaxValue, false, MoonstoneCondenserKind.MoonstonePlateArray));
                    _commandChat?.AddLogMessage("[color=#99ffcc]Queued potable cistern flush across all condensers.[/color]");
                }
                return true;
            }

            case "defrost":
            {
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint dfId) && dfId > 0u)
                {
                    _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                        MoonstoneCommandKind.DefrostNode, dfId, SVector3.Zero, SVector3.UnitX, 0.0f, false, MoonstoneCondenserKind.MoonstonePlateArray));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued lunar-plate defrost for condenser #{dfId}.[/color]");
                }
                else
                {
                    _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                        MoonstoneCommandKind.DefrostAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, false, MoonstoneCondenserKind.MoonstonePlateArray));
                    _commandChat?.AddLogMessage("[color=#99ffcc]Queued lunar-plate defrost across all condensers.[/color]");
                }
                return true;
            }

            case "clean":
            {
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint clId) && clId > 0u)
                {
                    _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                        MoonstoneCommandKind.CleanWeaveNode, clId, SVector3.Zero, SVector3.UnitX, 0.0f, false, MoonstoneCondenserKind.MoonstonePlateArray));
                    _commandChat?.AddLogMessage($"[color=#99ffcc]Queued silver mist-weave cleansing for condenser #{clId}.[/color]");
                }
                else
                {
                    _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                        MoonstoneCommandKind.CleanWeaveAll, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, false, MoonstoneCondenserKind.MoonstonePlateArray));
                    _commandChat?.AddLogMessage("[color=#99ffcc]Queued silver mist-weave cleansing across all condensers.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingMoonstoneRequests.Enqueue(new MoonstoneCommandRequest(
                    MoonstoneCommandKind.Reset, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, false, MoonstoneCondenserKind.MoonstonePlateArray));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued Moonstone Dew Condensers reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /moonstone [status|inspect [id]|place [plate|tower] [areaM2]|aperture [id] <pct>|chill <id> <pct>|drain [on|off|id]|defrost [id]|clean [id]|reset][/color]");
        return true;
    }

    private static void ApplyMoonstoneCommandLocked(MoonstoneDewCondenserEngine engine, MoonstoneCommandRequest req)
    {
        switch (req.Kind)
        {
            case MoonstoneCommandKind.Place:
                engine.RegisterCondenser(
                    req.Position,
                    req.DraftDirection,
                    req.CondenserKind,
                    req.FloatValue);
                break;
            case MoonstoneCommandKind.SetApertureNode:
                engine.SetWeaveAperture(req.NodeId, req.FloatValue);
                break;
            case MoonstoneCommandKind.SetApertureAll:
                engine.SetAllWeaveApertures(req.FloatValue);
                break;
            case MoonstoneCommandKind.SetChillNode:
                engine.SetMoonstoneChill(req.NodeId, req.FloatValue);
                break;
            case MoonstoneCommandKind.SetDrainValveNode:
                engine.SetCisternDrainValve(req.NodeId, req.BoolFlag);
                break;
            case MoonstoneCommandKind.SetDrainValveAll:
                engine.SetAllCisternDrainValves(req.BoolFlag);
                break;
            case MoonstoneCommandKind.DrainCisternNode:
                engine.DrainCistern(req.NodeId, req.FloatValue);
                break;
            case MoonstoneCommandKind.DrainCisternAll:
                engine.DrainAllCisterns();
                break;
            case MoonstoneCommandKind.DefrostNode:
                engine.TriggerDefrost(req.NodeId);
                break;
            case MoonstoneCommandKind.DefrostAll:
                engine.DefrostAll();
                break;
            case MoonstoneCommandKind.CleanWeaveNode:
                engine.CleanMistWeave(req.NodeId);
                break;
            case MoonstoneCommandKind.CleanWeaveAll:
                engine.CleanAllMistWeaves();
                break;
            case MoonstoneCommandKind.Reset:
                engine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralMoonstoneAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void SeedMoonstoneCondenserSiteVoxels(SVector3 anchor)
    {
        if (_voxelWorld == null)
        {
            return;
        }

        int ix = (int)MathF.Floor(anchor.X);
        int iy = (int)MathF.Floor(anchor.Y);
        int iz = (int)MathF.Floor(anchor.Z);

        // Seed subterranean fungal spore-caps & opalescent moonstone rim around the condenser site
        CoreVoxel sporeA = _voxelWorld.GetVoxel(ix - 2, iy, iz);
        if (sporeA.IsAir)
        {
            _voxelWorld.SetVoxel(ix - 2, iy, iz, CoreVoxel.CreateSolid(MaterialId.FloraSporeCap, 285, bioluminescence: 95).WithMoisture(0.88f));
        }

        CoreVoxel sporeB = _voxelWorld.GetVoxel(ix, iy, iz - 2);
        if (sporeB.IsAir)
        {
            _voxelWorld.SetVoxel(ix, iy, iz - 2, CoreVoxel.CreateSolid(MaterialId.FloraBioluminescentFungus, 284, bioluminescence: 120).WithMoisture(0.84f));
        }

        CoreVoxel moonstoneBase = _voxelWorld.GetVoxel(ix, iy - 1, iz);
        if (moonstoneBase.IsAir)
        {
            _voxelWorld.SetVoxel(ix, iy - 1, iz, CoreVoxel.CreateSolid(MaterialId.GemOpal, 278, bioluminescence: 70));
        }
    }

    private void EnsureMoonstoneVisualRoot()
    {
        if (!IsInsideTree())
        {
            return;
        }

        if (_moonstoneCondensersRoot == null || !IsInstanceValid(_moonstoneCondensersRoot))
        {
            _moonstoneCondensersRoot = new Node3D { Name = "MoonstoneDewCondensersRoot" };
            AddChild(_moonstoneCondensersRoot);
        }

        _moonstoneMatCisternStone ??= CreateMoonstoneCisternStoneShaderMaterial();
    }

    private void EnsureMoonstoneSlotVisual(int idx, in MoonstoneDewCondenserNode node)
    {
        if (_moonstoneNodeRoots[idx] != null && IsInstanceValid(_moonstoneNodeRoots[idx]))
        {
            return;
        }

        var slotRoot = new Node3D { Name = $"MoonstoneDewCondenser_{idx}" };
        _moonstoneCondensersRoot!.AddChild(slotRoot);

        _moonstonePlateMaterials[idx] ??= CreateMoonstonePlateShaderMaterial();
        _moonstoneWeaveMaterials[idx] ??= CreateMoonstoneSilverWeaveShaderMaterial();
        _moonstoneDewMaterials[idx] ??= CreateMoonstoneDewWaterShaderMaterial();

        var cisternMesh = new MeshInstance3D
        {
            Name = "SubterraneanCisternBasin",
            MaterialOverride = _moonstoneMatCisternStone,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(cisternMesh);

        var plateMesh = new MeshInstance3D
        {
            Name = "LunarChillMoonstonePlates",
            MaterialOverride = _moonstonePlateMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(plateMesh);

        var weaveFrameMesh = new MeshInstance3D
        {
            Name = "MistWeaveSilverFrame",
            MaterialOverride = _moonstoneMatCisternStone,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(weaveFrameMesh);

        var weaveCanopyMesh = new MeshInstance3D
        {
            Name = "SilverMeshMistWeaveCanopy",
            MaterialOverride = _moonstoneWeaveMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(weaveCanopyMesh);

        var waterLevelMesh = new MeshInstance3D
        {
            Name = "CisternPotableWaterSurface",
            MaterialOverride = _moonstoneDewMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        slotRoot.AddChild(waterLevelMesh);

        var dripCurtainMesh = new MeshInstance3D
        {
            Name = "VaporDripDewCurtain",
            MaterialOverride = _moonstoneDewMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Visible = false
        };
        slotRoot.AddChild(dripCurtainMesh);

        var overflowMesh = new MeshInstance3D
        {
            Name = "CisternOverflowTrickle",
            MaterialOverride = _moonstoneDewMaterials[idx],
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Visible = false
        };
        slotRoot.AddChild(overflowMesh);

        var label = new Label3D
        {
            Name = $"MoonstoneTelemetry_{idx}",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 22,
            OutlineSize = 4,
            Modulate = new GColor(0.84f, 0.94f, 1.0f)
        };
        slotRoot.AddChild(label);

        _moonstoneNodeRoots[idx] = slotRoot;
        _moonstoneCisternMeshes[idx] = cisternMesh;
        _moonstonePlateMeshes[idx] = plateMesh;
        _moonstoneWeaveFrameMeshes[idx] = weaveFrameMesh;
        _moonstoneWeaveCanopyMeshes[idx] = weaveCanopyMesh;
        _moonstoneWaterLevelMeshes[idx] = waterLevelMesh;
        _moonstoneDripCurtainMeshes[idx] = dripCurtainMesh;
        _moonstoneOverflowMeshes[idx] = overflowMesh;
        _moonstoneLabels[idx] = label;

        RebuildMoonstoneSlotMeshes(idx, in node);
    }

    private void RebuildMoonstoneSlotMeshes(int idx, in MoonstoneDewCondenserNode node)
    {
        _moonstoneCachedPlateArea[idx] = node.PlateAreaM2;
        _moonstoneCachedCisternCap[idx] = node.CisternCapacityLiters;
        _moonstoneCachedKind[idx] = node.Kind;

        float basinRadius = Math.Clamp(0.85f + MathF.Sqrt(node.CisternCapacityLiters) * 0.025f, 1.05f, 2.35f);
        float plateSpan = Math.Clamp(MathF.Sqrt(node.PlateAreaM2) * 0.68f, 0.95f, 2.60f);
        bool isTower = node.Kind == MoonstoneCondenserKind.SilverMistWeaveTower;

        if (_moonstoneCisternMeshes[idx] != null)
        {
            _moonstoneCisternMeshes[idx]!.Mesh = BuildCwSubterraneanCisternMesh(basinRadius);
        }

        if (_moonstonePlateMeshes[idx] != null)
        {
            _moonstonePlateMeshes[idx]!.Mesh = BuildCwMoonstonePlateArrayMesh(plateSpan, isTower);
        }

        if (_moonstoneWeaveFrameMeshes[idx] != null)
        {
            _moonstoneWeaveFrameMeshes[idx]!.Mesh = BuildCwMistWeaveFrameMesh(plateSpan, isTower);
        }

        if (_moonstoneWeaveCanopyMeshes[idx] != null)
        {
            _moonstoneWeaveCanopyMeshes[idx]!.Mesh = BuildCwSilverMistWeaveCanopyMesh(plateSpan, isTower);
        }

        if (_moonstoneWaterLevelMeshes[idx] != null)
        {
            _moonstoneWaterLevelMeshes[idx]!.Mesh = BuildCwCisternWaterSurfaceMesh(basinRadius * 0.82f);
        }

        if (_moonstoneDripCurtainMeshes[idx] != null)
        {
            _moonstoneDripCurtainMeshes[idx]!.Mesh = BuildCwVaporDripCurtainMesh(plateSpan * 0.72f, isTower ? 1.85f : 1.25f);
        }

        if (_moonstoneOverflowMeshes[idx] != null)
        {
            _moonstoneOverflowMeshes[idx]!.Mesh = BuildCwCisternOverflowStreamMesh(basinRadius);
        }
    }
}
