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
using CoreTaSnapshotFrame = Chimera.Core.Physics.ResonantFrostChimeSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="ResonantFrostChimeEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted
/// micro-voxel linear-motor housings via <see cref="VoxelToolMeshBuilder"/> alongside CW-wound
/// procedural <see cref="ArrayMesh"/> standing-wave/Stirling resonator tubes, finned cryogenic
/// cold-heads, and oscillating linear-motor pistons (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>,
/// zero BoxMesh/SphereMesh/CylinderMesh), displays per-unit <see cref="Label3D"/> Rott/impedance telemetry,
/// exposes an F3 debug line, and handles <c>/frostchime [status|place|drive|freq|reset|inspect]</c>.
/// </summary>
public partial class MainWorld
{
    private enum ThermoacousticCommandKind : byte
    {
        Place = 0,
        SetDriveWatts = 1,
        SetGlobalDriveScale = 2,
        SetFrequencyHz = 3,
        SetWaveMode = 4,
        Reset = 5
    }

    private readonly record struct ThermoacousticCommandRequest(
        ThermoacousticCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 AxisDirection,
        float FloatValue,
        ResonantFrostChimeWaveMode WaveMode,
        bool HasExplicitPosition);

    private readonly object _thermoacousticLock = new();
    private ResonantFrostChimeEngine? _thermoacousticEngine;
    private DoubleBufferedSnapshot<ResonantFrostChimeSnapshotBuffer>? _thermoacousticSnapshotBuffer;
    private readonly ConcurrentQueue<ThermoacousticCommandRequest> _pendingThermoacousticRequests = new();
    private bool _thermoacousticInitialized;

    private Node3D? _thermoacousticRoot;
    private ArrayMesh? _thermoacousticHousingMesh;
    private ArrayMesh? _thermoacousticResonatorMesh;
    private ArrayMesh? _thermoacousticPistonMesh;

    private StandardMaterial3D? _taMatResonating;
    private StandardMaterial3D? _taMatCryoLock;
    private StandardMaterial3D? _taMatOverheat;
    private StandardMaterial3D? _taMatStalled;
    private StandardMaterial3D? _taMatOffline;
    private StandardMaterial3D? _taMatResonatorCopper;
    private StandardMaterial3D? _taMatResonatorCryo;
    private StandardMaterial3D? _taMatPistonArmature;

    private readonly Node3D?[] _taNodeRoots = new Node3D?[ResonantFrostChimeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _taHousingMeshes = new MeshInstance3D?[ResonantFrostChimeEngine.MaxNodes];
    private readonly Node3D?[] _taAssemblyPivots = new Node3D?[ResonantFrostChimeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _taResonatorMeshes = new MeshInstance3D?[ResonantFrostChimeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _taPistonMeshes = new MeshInstance3D?[ResonantFrostChimeEngine.MaxNodes];
    private readonly Label3D?[] _taNodeLabels = new Label3D?[ResonantFrostChimeEngine.MaxNodes];
    private readonly ResonantFrostChimeStatus[] _lastRenderedTaStatus =
        new ResonantFrostChimeStatus[ResonantFrostChimeEngine.MaxNodes];
    private ulong _lastTaLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for thermoacoustic cryocoolers.</summary>
    public DoubleBufferedSnapshot<ResonantFrostChimeSnapshotBuffer>? ResonantFrostChimeSnapshotBuffer =>
        _thermoacousticSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of thermoacoustic cryocoolers.</summary>
    public ResonantFrostChimeSnapshotBuffer? LatestResonantFrostChimeSnapshot =>
        _thermoacousticSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook for <c>MainWorld.Startup.cs</c>: initializes a paired traveling-wave Stirling
    /// and standing-wave thermoacoustic pulse-tube cryocooler array on procedural terrain and publishes
    /// the baseline double-buffered snapshot.
    /// </summary>
    public void InitResonantFrostChimes()
    {
        SVector3 anchorA = ResolveProceduralThermoacousticAnchor(_shelterCenterPos.X + 10.0f, _shelterCenterPos.Z + 12.0f);
        SVector3 anchorB = ResolveProceduralThermoacousticAnchor(_shelterCenterPos.X + 15.0f, _shelterCenterPos.Z + 12.0f);

        lock (_thermoacousticLock)
        {
            _thermoacousticEngine ??= new ResonantFrostChimeEngine();
            _thermoacousticEngine.Reset();
            _thermoacousticEngine.AttachFluxBus(_causalFluxBus);
            _thermoacousticEngine.AttachUnifiedField(_unifiedPotentialField);

            _thermoacousticEngine.RegisterCryocooler(
                anchorA,
                new SVector3(0.0f, 0.0f, 1.0f),
                targetDriveWatts: 780.0f,
                operatingFrequencyHz: 60.0f,
                waveMode: ResonantFrostChimeWaveMode.SpiralWindChime);

            _thermoacousticEngine.RegisterCryocooler(
                anchorB,
                new SVector3(-1.0f, 0.0f, 0.0f),
                targetDriveWatts: 620.0f,
                operatingFrequencyHz: 49.0f,
                waveMode: ResonantFrostChimeWaveMode.StandingWave);

            _thermoacousticEngine.Step(
                0UL,
                _voxelWorld,
                fluxBus: _causalFluxBus,
                unifiedField: _unifiedPotentialField);

            _thermoacousticSnapshotBuffer = _thermoacousticEngine.SnapshotBuffer;
            _thermoacousticInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureThermoacousticVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureThermoacousticVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook for <c>MainWorld.SimulationWorker.cs</c>:
    /// drains queued commands, steps <see cref="ResonantFrostChimeEngine"/> against
    /// <see cref="UnifiedPotentialField"/>, <see cref="VoxelWorld"/>, and <see cref="CausalFluxBus"/>,
    /// and publishes an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepResonantFrostChimes(ulong microTick)
    {
        lock (_thermoacousticLock)
        {
            if (!_thermoacousticInitialized || _thermoacousticEngine == null || _thermoacousticSnapshotBuffer == null)
            {
                InitResonantFrostChimes();
            }

            ResonantFrostChimeEngine engine = _thermoacousticEngine!;
            DrainThermoacousticCommandsLocked(engine);
            engine.Step(
                microTick,
                _voxelWorld,
                fluxBus: _causalFluxBus,
                unifiedField: _unifiedPotentialField);
            _thermoacousticSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook for <c>MainWorld.Process.cs</c>: updates sculpted micro-voxel
    /// linear-motor housings, CW-wound standing/traveling-wave resonator tubes, finned cryogenic
    /// cold-heads, oscillating linear-motor piston armatures, and <see cref="Label3D"/> telemetry.
    /// </summary>
    public void RenderResonantFrostChimes()
    {
        ResonantFrostChimeSnapshotBuffer? snap = _thermoacousticSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureThermoacousticVisuals();
        if (_thermoacousticRoot == null)
        {
            return;
        }

        bool anyActive = snap.NodeCount > 0 && !_isPaused;
        _thermoacousticRoot.Visible = anyActive;
        if (!anyActive)
        {
            return;
        }

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastTaLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastTaLabelRefreshTick = labelBucket;
        }

        int count = Math.Min(snap.NodeCount, ResonantFrostChimeEngine.MaxNodes);
        for (int i = 0; i < count; i++)
        {
            ref readonly ResonantFrostChimeNode node = ref snap.Nodes[i];
            Node3D? nodeRoot = _taNodeRoots[i];
            MeshInstance3D? housingMesh = _taHousingMeshes[i];
            Node3D? assemblyPivot = _taAssemblyPivots[i];
            MeshInstance3D? resonatorMesh = _taResonatorMeshes[i];
            MeshInstance3D? pistonMesh = _taPistonMeshes[i];
            Label3D? label = _taNodeLabels[i];

            if (nodeRoot == null || housingMesh == null || assemblyPivot == null ||
                resonatorMesh == null || pistonMesh == null || label == null)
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

            GVector3 axisDir = new(node.AxisDirection.X, node.AxisDirection.Y, node.AxisDirection.Z);
            if (axisDir.LengthSquared() < 1e-6f)
            {
                axisDir = GVector3.Back;
            }
            else
            {
                axisDir = axisDir.Normalized();
            }

            GVector3 zAxis = axisDir;
            GVector3 upHint = MathF.Abs(axisDir.Y) > 0.94f ? GVector3.Forward : GVector3.Up;
            GVector3 xAxis = upHint.Cross(zAxis).Normalized();
            GVector3 yAxis = zAxis.Cross(xAxis).Normalized();

            Basis orientedBasis = new(xAxis, yAxis, zAxis);
            housingMesh.Basis = orientedBasis;

            assemblyPivot.Position = new GVector3(0.0f, 0.72f, 0.0f);
            assemblyPivot.Basis = orientedBasis;

            // Animate linear-motor acoustic piston displacement along the resonator axis (scaled for visibility)
            float pistonOffsetMeters = Math.Clamp(node.LinearPistonDispMm * 0.0045f, -0.09f, 0.09f);
            pistonMesh.Position = new GVector3(0.0f, 0.0f, -0.18f + pistonOffsetMeters);

            StandardMaterial3D stateMat = ResolveThermoacousticHousingMaterial(in node);
            housingMesh.MaterialOverride = stateMat;

            resonatorMesh.MaterialOverride = node.Status switch
            {
                ResonantFrostChimeStatus.ChimeOverheat => _taMatOverheat,
                ResonantFrostChimeStatus.Stalled => _taMatStalled,
                ResonantFrostChimeStatus.RimeLocked => _taMatResonatorCryo,
                _ => _taMatResonatorCopper
            };

            pistonMesh.MaterialOverride = node.Status == ResonantFrostChimeStatus.ChimeOverheat
                ? _taMatOverheat
                : _taMatPistonArmature;

            bool statusChanged = _lastRenderedTaStatus[i] != node.Status;
            _lastRenderedTaStatus[i] = node.Status;

            if (refreshLabels || statusChanged)
            {
                UpdateThermoacousticTelemetryLabel(label, in node);
            }
        }

        for (int i = count; i < ResonantFrostChimeEngine.MaxNodes; i++)
        {
            if (_taNodeRoots[i] != null)
            {
                _taNodeRoots[i]!.Visible = false;
            }
        }
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetResonantFrostChimesDebugLine()
    {
        ResonantFrostChimeSnapshotBuffer? snap = LatestResonantFrostChimeSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Resonant Frost-Chimes: Offline";
        }

        CoreTaSnapshotFrame s = snap.Summary;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Resonant Frost-Chimes: Chimes={0} (Song={1}, FrostLock={2}, Overheat={3}, Stall={4}) | ColdMean={5:F1}K (Min={6:F1}K) | Hearth={7:F1}K | Tone={8:E2} | WaveP={9:F1}kPa | Chill={10:F2} | Loss={11:F2} [/frostchime]",
            s.ActiveNodeCount,
            s.ResonatingCount,
            s.CryoLockCount,
            s.OverheatCount,
            s.StalledCount,
            s.MeanColdHeadTempK,
            s.MinColdHeadTempK,
            s.MeanHotHxTempK,
            s.MeanAcousticImpedance,
            s.MeanPressureAmplitudeKpa,
            s.TotalRottCoolingKw,
            s.TotalLossesKw);
    }

    /// <summary>
    /// Handles <c>/frostchime [status|place|drive|freq|reset|inspect]</c> Command Chat directives
    /// for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleResonantFrostChimesCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/frostchime" && verb != "frostchime")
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
                ResonantFrostChimeWaveMode mode = ResonantFrostChimeWaveMode.SpiralWindChime;

                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                    if (parts.Length >= 6 && parts[5].Equals("standing", StringComparison.OrdinalIgnoreCase))
                    {
                        mode = ResonantFrostChimeWaveMode.StandingWave;
                    }
                }
                else
                {
                    for (int i = 2; i < parts.Length; i++)
                    {
                        if (parts[i].Equals("standing", StringComparison.OrdinalIgnoreCase))
                        {
                            mode = ResonantFrostChimeWaveMode.StandingWave;
                            break;
                        }
                    }
                }

                float yaw = _cameraController?.HeroYaw ?? 0.0f;
                SVector3 axisDir = new(-MathF.Sin(yaw), 0.0f, -MathF.Cos(yaw));
                if (axisDir.LengthSquared() < 1e-4f) axisDir = SVector3.UnitZ;
                axisDir = SVector3.Normalize(axisDir);

                _pendingThermoacousticRequests.Enqueue(new ThermoacousticCommandRequest(
                    ThermoacousticCommandKind.Place,
                    NodeId: 0u,
                    Position: targetPos,
                    AxisDirection: axisDir,
                    FloatValue: ResonantFrostChimeEngine.DefaultDriveWatts,
                    WaveMode: mode,
                    HasExplicitPosition: hasCoords));

                _commandChat?.AddLogMessage($"[color=#72f2ff]🔊 Resonant Frost-Chime:[/color] Queued {mode} frost-chime horn placement.");
                TriggerAlertBanner("🔊 Resonant Frost-Chime Queued", 2.0f, new GColor(0.45f, 0.94f, 1.0f));
                return true;
            }

            case "drive":
            {
                if (parts.Length < 3)
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /frostchime drive <power 0..2500> [nodeId] | /frostchime drive scale <0..2> | /frostchime drive <standing|spiral> [nodeId]");
                    return true;
                }

                if (parts[2].Equals("scale", StringComparison.OrdinalIgnoreCase))
                {
                    if (parts.Length < 4 ||
                        !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float scale) ||
                        !float.IsFinite(scale))
                    {
                        _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /frostchime drive scale <0..2>");
                        return true;
                    }

                    float clampedScale = Math.Clamp(scale, 0.0f, 2.0f);
                    _pendingThermoacousticRequests.Enqueue(new ThermoacousticCommandRequest(
                        ThermoacousticCommandKind.SetGlobalDriveScale,
                        NodeId: 0u,
                        Position: default,
                        AxisDirection: default,
                        FloatValue: clampedScale,
                        WaveMode: ResonantFrostChimeWaveMode.SpiralWindChime,
                        HasExplicitPosition: false));

                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "[color=#72f2ff]🔊 Frost-Chime Drive:[/color] Global bellows song-drive scale set to {0:F2}x.",
                        clampedScale));
                    return true;
                }

                uint nodeId = 0u;
                if (parts.Length >= 4)
                {
                    uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out nodeId);
                }

                string arg = parts[2].ToLowerInvariant();
                if (arg == "standing" || arg == "spiral")
                {
                    ResonantFrostChimeWaveMode mode = arg == "standing"
                        ? ResonantFrostChimeWaveMode.StandingWave
                        : ResonantFrostChimeWaveMode.SpiralWindChime;

                    _pendingThermoacousticRequests.Enqueue(new ThermoacousticCommandRequest(
                        ThermoacousticCommandKind.SetWaveMode,
                        NodeId: nodeId,
                        Position: default,
                        AxisDirection: default,
                        FloatValue: 0.0f,
                        WaveMode: mode,
                        HasExplicitPosition: false));

                    _commandChat?.AddLogMessage(nodeId > 0u
                        ? $"[color=#72f2ff]🔊 Frost-Chime #{nodeId}:[/color] Chime cadence switched to {mode}."
                        : $"[color=#72f2ff]🔊 Frost-Chime Array:[/color] Chime cadence switched to {mode}.");
                    return true;
                }

                if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float watts) ||
                    !float.IsFinite(watts))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /frostchime drive <power 0..2500> [nodeId]");
                    return true;
                }

                float clampedWatts = Math.Clamp(
                    watts,
                    ResonantFrostChimeEngine.MinDriveWatts,
                    ResonantFrostChimeEngine.MaxDriveWatts);

                _pendingThermoacousticRequests.Enqueue(new ThermoacousticCommandRequest(
                    ThermoacousticCommandKind.SetDriveWatts,
                    NodeId: nodeId,
                    Position: default,
                    AxisDirection: default,
                    FloatValue: clampedWatts,
                    WaveMode: ResonantFrostChimeWaveMode.SpiralWindChime,
                    HasExplicitPosition: false));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    nodeId > 0u
                        ? "[color=#72f2ff]🔊 Frost-Chime #{0}:[/color] Target song-drive set to {1:F0}."
                        : "[color=#72f2ff]🔊 Frost-Chime Array:[/color] Target song-drive set to {1:F0}.",
                    nodeId,
                    clampedWatts));
                return true;
            }

            case "freq":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float freqHz) ||
                    !float.IsFinite(freqHz))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /frostchime freq <hz 20..240> [nodeId]");
                    return true;
                }

                uint nodeId = 0u;
                if (parts.Length >= 4)
                {
                    uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out nodeId);
                }

                float clampedFreq = Math.Clamp(
                    freqHz,
                    ResonantFrostChimeEngine.MinFrequencyHz,
                    ResonantFrostChimeEngine.MaxFrequencyHz);

                _pendingThermoacousticRequests.Enqueue(new ThermoacousticCommandRequest(
                    ThermoacousticCommandKind.SetFrequencyHz,
                    NodeId: nodeId,
                    Position: default,
                    AxisDirection: default,
                    FloatValue: clampedFreq,
                    WaveMode: ResonantFrostChimeWaveMode.SpiralWindChime,
                    HasExplicitPosition: false));

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    nodeId > 0u
                        ? "[color=#72f2ff]🎵 Frost-Chime #{0}:[/color] Chime pitch tuned to {1:F1} Hz."
                        : "[color=#72f2ff]🎵 Frost-Chime Array:[/color] Chime pitch tuned to {1:F1} Hz.",
                    nodeId,
                    clampedFreq));
                return true;
            }

            case "reset":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3)
                {
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out nodeId);
                }

                _pendingThermoacousticRequests.Enqueue(new ThermoacousticCommandRequest(
                    ThermoacousticCommandKind.Reset,
                    NodeId: nodeId,
                    Position: default,
                    AxisDirection: default,
                    FloatValue: 0.0f,
                    WaveMode: ResonantFrostChimeWaveMode.SpiralWindChime,
                    HasExplicitPosition: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#80deea]↺ Frost-Chime #{nodeId}:[/color] Chime heat & song stall reset queued."
                    : "[color=#80deea]↺ Frost-Chime Array:[/color] Full chime heat & song reset queued.");
                return true;
            }

            case "inspect":
            {
                ResonantFrostChimeSnapshotBuffer? snap = LatestResonantFrostChimeSnapshot;
                if (snap == null || !snap.Initialized || snap.NodeCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🔊 Resonant Frost-Chimes:[/color] No active chimes to inspect.");
                    return true;
                }

                uint requestedId = 0u;
                bool hasId = parts.Length >= 3 &&
                             uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedId);

                ResonantFrostChimeNode inspected = default;
                bool found;
                if (hasId)
                {
                    found = TryFindThermoacousticSnapshotNode(snap, requestedId, out inspected);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    found = TryFindNearestThermoacousticSnapshotNode(snap, heroPos, out inspected);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]🔊 Frost-Chime #{requestedId}:[/color] Chime not found.");
                    return true;
                }

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#72f2ff]🔍 Frost-Chime #{0} [{1} | {2}][/color] @ ({3:F1},{4:F1},{5:F1})\n" +
                    "  Temps: ColdTip={6:F1}K ({7:F1}°C){8} | Hearth={9:F1}K ({10:F1}°C) | Ambient={11:F1}K\n" +
                    "  Song: Pitch={12:F1}/{13:F1}Hz | Tone={14:E3} | AirDens={15:F2} kg/m^3 | Speed={16:F0} m/s\n" +
                    "  Wave: WaveP={17:F1}kPa | Gust={18:F2}m/s | Phase={19:F2}rad | Ring={20:F1}dB | Depth={21:F3}/{22:F3}mm\n" +
                    "  Chill: Gross={23:F1} | HeatLoss={24:F1} | DragLoss={25:F1} | Net={26:F1} | Drive={27:F0} | Yield={28:F1}%",
                    inspected.NodeId,
                    inspected.Status,
                    inspected.WaveMode,
                    inspected.Position.X, inspected.Position.Y, inspected.Position.Z,
                    inspected.ColdHeadTempK, inspected.ColdHeadTempC,
                    inspected.IsCryoLocked ? " [FROST-LOCK]" : string.Empty,
                    inspected.HotHeatExchangerTempK, inspected.HotHeatExchangerTempC,
                    inspected.AmbientTempK,
                    inspected.OperatingFrequencyHz, inspected.ResonantFrequencyHz,
                    inspected.AcousticImpedance,
                    inspected.GasDensityKgM3,
                    inspected.SpeedOfSoundMps,
                    inspected.PressureAmplitudePa * 0.001f,
                    inspected.VelocityAmplitudeMps,
                    inspected.PhaseAngleRad,
                    inspected.AcousticSplDb,
                    inspected.ThermalPenetrationMm,
                    inspected.ViscousPenetrationMm,
                    inspected.RottCoolingPowerWatts,
                    inspected.ThermalLossWatts,
                    inspected.ViscousLossWatts,
                    inspected.NetCoolingWatts,
                    inspected.DrivePowerWatts,
                    inspected.CarnotEfficiencyRatio * 100.0f));
                return true;
            }

            case "status":
            default:
            {
                ResonantFrostChimeSnapshotBuffer? snap = LatestResonantFrostChimeSnapshot;
                if (snap == null || !snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🔊 Resonant Frost-Chimes:[/color] Not yet initialized.");
                    return true;
                }

                CoreTaSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#72f2ff]🔊 Resonant Frost-Chimes ({0} chimes | FrostLock={1} | Overheat={2} | Stall={3} | Scale={4:F2}x):[/color] " +
                    "ColdMean={5:F1}K (Min={6:F1}K) | Hearth={7:F1}K | Tone={8:E2} | WaveP={9:F1}kPa | Chill={10:F2} | Losses={11:F2}",
                    s.ActiveNodeCount,
                    s.CryoLockCount,
                    s.OverheatCount,
                    s.StalledCount,
                    snap.GlobalDriveScale,
                    s.MeanColdHeadTempK,
                    s.MinColdHeadTempK,
                    s.MeanHotHxTempK,
                    s.MeanAcousticImpedance,
                    s.MeanPressureAmplitudeKpa,
                    s.TotalRottCoolingKw,
                    s.TotalLossesKw));

                int limit = Math.Min(snap.NodeCount, 8);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly ResonantFrostChimeNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • #{0} [{1}|{2}] @ ({3:F1},{4:F1},{5:F1}): Cold={6:F1}K ({7:F1}°C) | Pitch={8:F1}Hz | WaveP={9:F1}kPa | Chill={10:F0} | Drive={11:F0}",
                        n.NodeId,
                        n.Status,
                        n.WaveMode,
                        n.Position.X, n.Position.Y, n.Position.Z,
                        n.ColdHeadTempK,
                        n.ColdHeadTempC,
                        n.OperatingFrequencyHz,
                        n.PressureAmplitudePa * 0.001f,
                        n.NetCoolingWatts,
                        n.DrivePowerWatts));
                }

                return true;
            }
        }
    }

    private SVector3 ResolveProceduralThermoacousticAnchor(float targetX, float targetZ)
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

    private void DrainThermoacousticCommandsLocked(ResonantFrostChimeEngine engine)
    {
        while (_pendingThermoacousticRequests.TryDequeue(out ThermoacousticCommandRequest req))
        {
            switch (req.Kind)
            {
                case ThermoacousticCommandKind.Place:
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
                        placePos = ResolveProceduralThermoacousticAnchor(heroPos.X + 2.5f, heroPos.Z + 2.5f);
                    }

                    uint newId = engine.RegisterCryocooler(
                        placePos,
                        req.AxisDirection,
                        targetDriveWatts: req.FloatValue,
                        waveMode: req.WaveMode);

                    if (newId > 0u && _voxelWorld != null)
                    {
                        int bx = (int)MathF.Floor(placePos.X);
                        int by = (int)MathF.Floor(placePos.Y);
                        int bz = (int)MathF.Floor(placePos.Z);
                        UnifiedPotentialField.CommitConservativeVoxelSet(
                            _voxelWorld,
                            bx, by - 1, bz,
                            CoreVoxel.CreateArchitectural(MaterialId.MetalSteel),
                            _unifiedPotentialField);
                        RequestRemesh(RemeshWriter.Construction);
                    }
                    break;
                }

                case ThermoacousticCommandKind.SetDriveWatts:
                    if (req.NodeId > 0u)
                    {
                        engine.SetNodeDriveWatts(req.NodeId, req.FloatValue);
                    }
                    else
                    {
                        ReadOnlySpan<ResonantFrostChimeNode> nodes = engine.Nodes;
                        for (int i = 0; i < nodes.Length; i++)
                        {
                            engine.SetNodeDriveWatts(nodes[i].NodeId, req.FloatValue);
                        }
                    }
                    break;

                case ThermoacousticCommandKind.SetGlobalDriveScale:
                    engine.SetGlobalDriveScale(req.FloatValue);
                    break;

                case ThermoacousticCommandKind.SetFrequencyHz:
                    if (req.NodeId > 0u)
                    {
                        engine.SetNodeFrequencyHz(req.NodeId, req.FloatValue);
                    }
                    else
                    {
                        ReadOnlySpan<ResonantFrostChimeNode> nodes = engine.Nodes;
                        for (int i = 0; i < nodes.Length; i++)
                        {
                            engine.SetNodeFrequencyHz(nodes[i].NodeId, req.FloatValue);
                        }
                    }
                    break;

                case ThermoacousticCommandKind.SetWaveMode:
                    if (req.NodeId > 0u)
                    {
                        engine.SetWaveMode(req.NodeId, req.WaveMode);
                    }
                    else
                    {
                        engine.SetAllWaveModes(req.WaveMode);
                    }
                    break;

                case ThermoacousticCommandKind.Reset:
                    if (req.NodeId > 0u)
                    {
                        engine.RecoverNode(req.NodeId);
                    }
                    else
                    {
                        engine.ResetAllNodesThermalState();
                    }
                    break;
            }
        }
    }

    private StandardMaterial3D ResolveThermoacousticHousingMaterial(in ResonantFrostChimeNode node) =>
        node.Status switch
        {
            ResonantFrostChimeStatus.ChimeOverheat => _taMatOverheat!,
            ResonantFrostChimeStatus.Stalled => _taMatStalled!,
            ResonantFrostChimeStatus.RimeLocked => _taMatCryoLock!,
            ResonantFrostChimeStatus.Offline => _taMatOffline!,
            _ => _taMatResonating!
        };

    private static void UpdateThermoacousticTelemetryLabel(Label3D label, in ResonantFrostChimeNode node)
    {
        if (node.Status == ResonantFrostChimeStatus.ChimeOverheat)
        {
            label.Modulate = new GColor(1.0f, 0.28f, 0.18f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "FROST-CHIME #{0} [OVERHEAT]\nHearth={1:F1}K | Cold={2:F1}K | /frostchime reset {0}",
                node.NodeId, node.HotHeatExchangerTempK, node.ColdHeadTempK);
            return;
        }

        if (node.Status == ResonantFrostChimeStatus.Stalled)
        {
            label.Modulate = new GColor(1.0f, 0.65f, 0.20f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "FROST-CHIME #{0} [STALLED]\nPitch={1:F1}Hz (Target={2:F1}Hz) | /frostchime reset {0}",
                node.NodeId, node.OperatingFrequencyHz, node.ResonantFrequencyHz);
            return;
        }

        label.Modulate = node.IsCryoLocked
            ? new GColor(0.45f, 0.96f, 1.0f)
            : new GColor(0.64f, 0.88f, 1.0f);

        label.Text = string.Format(
            CultureInfo.InvariantCulture,
            "FROST-CHIME #{0} [{1}|{2}]\nCold={3:F1}K ({4:F1}°C){5} | {6:F1}Hz | WaveP={7:F1}kPa | Chill={8:F0}",
            node.NodeId,
            node.Status,
            node.WaveMode == ResonantFrostChimeWaveMode.SpiralWindChime ? "Song-Loop" : "Standing",
            node.ColdHeadTempK,
            node.ColdHeadTempC,
            node.IsCryoLocked ? " FROST" : string.Empty,
            node.OperatingFrequencyHz,
            node.PressureAmplitudePa * 0.001f,
            node.NetCoolingWatts);
    }

    private static bool TryFindThermoacousticSnapshotNode(
        ResonantFrostChimeSnapshotBuffer snap,
        uint nodeId,
        out ResonantFrostChimeNode node)
    {
        int count = Math.Min(snap.NodeCount, ResonantFrostChimeEngine.MaxNodes);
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

    private static bool TryFindNearestThermoacousticSnapshotNode(
        ResonantFrostChimeSnapshotBuffer snap,
        SVector3 pos,
        out ResonantFrostChimeNode node)
    {
        int count = Math.Min(snap.NodeCount, ResonantFrostChimeEngine.MaxNodes);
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

    private void EnsureThermoacousticVisuals()
    {
        if (_thermoacousticRoot != null && IsInstanceValid(_thermoacousticRoot))
        {
            return;
        }

        if (!IsInsideTree())
        {
            return;
        }

        _thermoacousticRoot = new Node3D { Name = "ResonantFrostChimesRoot", Visible = false };
        AddChild(_thermoacousticRoot);

        _thermoacousticHousingMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildLinearMotorHousingMicroVoxels());
        _thermoacousticResonatorMesh ??= BuildResonatorAndColdHeadArrayMesh(segments: 20);
        _thermoacousticPistonMesh ??= BuildLinearPistonShuttleArrayMesh(segments: 16);

        _taMatResonating ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.18f, 0.72f, 0.94f),
            EmissionEnergyMultiplier = 0.25f,
            Metallic = 0.58f,
            Roughness = 0.34f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _taMatCryoLock ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.45f, 0.96f, 1.0f),
            EmissionEnergyMultiplier = 0.65f,
            Metallic = 0.38f,
            Roughness = 0.18f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _taMatOverheat ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.26f, 0.14f),
            EmissionEnergyMultiplier = 1.05f,
            Metallic = 0.48f,
            Roughness = 0.40f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _taMatStalled ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.95f, 0.60f, 0.14f),
            EmissionEnergyMultiplier = 0.55f,
            Metallic = 0.52f,
            Roughness = 0.42f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _taMatOffline ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.46f,
            Roughness = 0.52f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _taMatResonatorCopper ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.24f, 0.72f, 0.88f),
            EmissionEnergyMultiplier = 0.22f,
            Metallic = 0.72f,
            Roughness = 0.26f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _taMatResonatorCryo ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.42f, 0.94f, 1.0f),
            EmissionEnergyMultiplier = 0.62f,
            Metallic = 0.48f,
            Roughness = 0.18f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _taMatPistonArmature ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.92f, 0.62f, 0.24f),
            EmissionEnergyMultiplier = 0.35f,
            Metallic = 0.78f,
            Roughness = 0.22f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < ResonantFrostChimeEngine.MaxNodes; i++)
        {
            var nodeRoot = new Node3D { Name = $"ThermoacousticNode_{i}", Visible = false };
            var housing = new MeshInstance3D
            {
                Name = $"LinearMotorHousing_{i}",
                Mesh = _thermoacousticHousingMesh,
                MaterialOverride = _taMatResonating
            };

            var assemblyPivot = new Node3D { Name = $"ResonatorAssembly_{i}" };
            var resonator = new MeshInstance3D
            {
                Name = $"PulseTubeResonator_{i}",
                Mesh = _thermoacousticResonatorMesh,
                MaterialOverride = _taMatResonatorCopper
            };
            var piston = new MeshInstance3D
            {
                Name = $"LinearPistonShuttle_{i}",
                Mesh = _thermoacousticPistonMesh,
                MaterialOverride = _taMatPistonArmature
            };

            var label = new Label3D
            {
                Name = $"ThermoacousticTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 1.95f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 22,
                OutlineSize = 5,
                NoDepthTest = false
            };

            assemblyPivot.AddChild(resonator);
            assemblyPivot.AddChild(piston);

            nodeRoot.AddChild(housing);
            nodeRoot.AddChild(assemblyPivot);
            nodeRoot.AddChild(label);
            _thermoacousticRoot.AddChild(nodeRoot);

            _taNodeRoots[i] = nodeRoot;
            _taHousingMeshes[i] = housing;
            _taAssemblyPivots[i] = assemblyPivot;
            _taResonatorMeshes[i] = resonator;
            _taPistonMeshes[i] = piston;
            _taNodeLabels[i] = label;
        }
    }

    /// <summary>
    /// Builds the procedural <see cref="ArrayMesh"/> for the standing-wave / traveling-wave Stirling
    /// pulse-tube resonator assembly: rear acoustic compliance plenum, pressure-oscillator barrel,
    /// regenerator stack flange, tapered pulse tube, and 10-fin cryogenic copper cold-head turret
    /// with strict Godot 4 CW winding for <c>CullModeEnum.Back</c>.
    /// </summary>
    private static ArrayMesh BuildResonatorAndColdHeadArrayMesh(int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor steelBright = new(0.68f, 0.78f, 0.88f);
        GColor steelMid = new(0.38f, 0.46f, 0.56f);
        GColor steelDark = new(0.18f, 0.22f, 0.28f);
        GColor copperBright = new(0.95f, 0.68f, 0.36f);
        GColor copperMid = new(0.76f, 0.45f, 0.18f);
        GColor copperDark = new(0.42f, 0.22f, 0.10f);
        GColor cryoFrostBright = new(0.64f, 0.96f, 1.0f);
        GColor cryoFrostMid = new(0.34f, 0.76f, 0.92f);
        GColor cryoFrostDark = new(0.16f, 0.42f, 0.58f);

        // 1. Rear Stirling compliance buffer dome (-0.64 -> -0.34)
        AddTaperedCylinderZCw(st, z0: -0.64f, r0: 0.12f, z1: -0.52f, r1: 0.24f, segments, steelBright, steelMid, steelDark, capBack: true, capFront: false);
        AddTaperedCylinderZCw(st, z0: -0.52f, r0: 0.24f, z1: -0.34f, r1: 0.24f, segments, steelBright, steelMid, steelDark, capBack: false, capFront: true);

        // 2. Central acoustic pressure-wave resonator sleeve (-0.12 -> +0.18)
        AddTaperedCylinderZCw(st, z0: -0.12f, r0: 0.16f, z1: 0.18f, r1: 0.16f, segments, copperBright, copperMid, copperDark, capBack: true, capFront: true);

        // 3. Hot aftercooler flange & regenerator stack collar (+0.18 -> +0.34)
        AddTaperedCylinderZCw(st, z0: 0.18f, r0: 0.21f, z1: 0.28f, r1: 0.21f, segments, copperBright, copperMid, copperDark, capBack: true, capFront: true);
        AddTaperedCylinderZCw(st, z0: 0.28f, r0: 0.12f, z1: 0.54f, r1: 0.09f, segments, steelBright, steelMid, steelDark, capBack: true, capFront: true);

        // 4. Frosted cryogenic pulse-tube cold-head core (+0.54 -> +0.86)
        AddTaperedCylinderZCw(st, z0: 0.54f, r0: 0.15f, z1: 0.84f, r1: 0.14f, segments, cryoFrostBright, cryoFrostMid, cryoFrostDark, capBack: true, capFront: true);

        // 5. Radial cryogenic cold-head fins (10 stacked heat-extraction discs along +0.57 .. +0.81)
        const int finCount = 8;
        for (int f = 0; f < finCount; f++)
        {
            float zFin0 = 0.565f + (f * 0.032f);
            float zFin1 = zFin0 + 0.012f;
            float rFin = 0.23f - (f * 0.006f);
            AddTaperedCylinderZCw(st, zFin0, rFin, zFin1, rFin, segments, cryoFrostBright, cryoFrostMid, cryoFrostDark, capBack: true, capFront: true);
        }

        // 6. Inertance feedback tube arching above the pulse tube (+0.18 -> +0.64)
        AddThermoacousticOrientedBoxCw(
            st,
            new GVector3(0.0f, 0.24f, 0.42f),
            GVector3.Right * 0.026f,
            GVector3.Up * 0.026f,
            GVector3.Back * 0.24f,
            copperBright,
            copperDark);
        AddThermoacousticOrientedBoxCw(
            st,
            new GVector3(0.0f, 0.16f, 0.66f),
            GVector3.Right * 0.026f,
            GVector3.Up * 0.10f,
            GVector3.Back * 0.026f,
            cryoFrostBright,
            cryoFrostDark);
        AddThermoacousticOrientedBoxCw(
            st,
            new GVector3(0.0f, 0.16f, 0.22f),
            GVector3.Right * 0.026f,
            GVector3.Up * 0.10f,
            GVector3.Back * 0.026f,
            copperBright,
            copperDark);

        return st.Commit();
    }

    /// <summary>
    /// Builds the oscillating linear-motor permanent-magnet piston shuttle <see cref="ArrayMesh"/>
    /// with strict Godot 4 CW winding for <c>CullModeEnum.Back</c>.
    /// </summary>
    private static ArrayMesh BuildLinearPistonShuttleArrayMesh(int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor bronzeHighlight = new(0.95f, 0.72f, 0.36f);
        GColor bronzeMid = new(0.74f, 0.48f, 0.20f);
        GColor bronzeShadow = new(0.38f, 0.22f, 0.08f);

        AddTaperedCylinderZCw(st, z0: -0.11f, r0: 0.13f, z1: 0.11f, r1: 0.13f, segments, bronzeHighlight, bronzeMid, bronzeShadow, capBack: true, capFront: true);
        AddTaperedCylinderZCw(st, z0: -0.16f, r0: 0.06f, z1: 0.16f, r1: 0.06f, segments, bronzeHighlight, bronzeMid, bronzeShadow, capBack: true, capFront: true);

        return st.Commit();
    }

    private static void AddTaperedCylinderZCw(
        SurfaceTool st,
        float z0, float r0,
        float z1, float r1,
        int segments,
        GColor highlightColor,
        GColor midColor,
        GColor shadowColor,
        bool capBack,
        bool capFront)
    {
        GVector3 backCenter = new(0.0f, 0.0f, z0);
        GVector3 frontCenter = new(0.0f, 0.0f, z1);

        for (int s = 0; s < segments; s++)
        {
            float a0 = (s / (float)segments) * MathF.Tau;
            float a1 = ((s + 1) / (float)segments) * MathF.Tau;
            float aMid = 0.5f * (a0 + a1);

            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            GVector3 p0 = new(c0 * r0, s0 * r0, z0);
            GVector3 p1 = new(c1 * r0, s1 * r0, z0);
            GVector3 p2 = new(c1 * r1, s1 * r1, z1);
            GVector3 p3 = new(c0 * r1, s0 * r1, z1);

            GVector3 sideNormal = new GVector3(MathF.Cos(aMid), MathF.Sin(aMid), 0.0f).Normalized();
            GColor sideColor = sideNormal.Y > 0.35f
                ? highlightColor
                : (sideNormal.Y < -0.35f ? shadowColor : midColor);

            // (p0, p1, p2, p3) is CCW from outside (+sideNormal); AddThermoacousticQuadCw emits CW (p0, p2, p1) + (p0, p3, p2)
            AddThermoacousticQuadCw(st, p0, p1, p2, p3, sideNormal, sideColor);

            if (capFront && r1 > 1e-4f)
            {
                // Front (+Z) cap: CW when viewed from +Z is (frontCenter, p2, p3)
                st.SetNormal(GVector3.Back);
                st.SetColor(highlightColor);
                st.AddVertex(frontCenter);
                st.AddVertex(p2);
                st.AddVertex(p3);
            }

            if (capBack && r0 > 1e-4f)
            {
                // Back (-Z) cap: CW when viewed from -Z is (backCenter, p0, p1)
                st.SetNormal(GVector3.Forward);
                st.SetColor(shadowColor);
                st.AddVertex(backCenter);
                st.AddVertex(p0);
                st.AddVertex(p1);
            }
        }
    }

    private static void AddThermoacousticQuadCw(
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

    private static void AddThermoacousticOrientedBoxCw(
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

        AddThermoacousticQuadCw(st, npp, ppp, ppn, npn, ny, lightColor);       // +Y top
        AddThermoacousticQuadCw(st, nnn, pnn, pnp, nnp, -ny, shadowColor);     // -Y bottom
        AddThermoacousticQuadCw(st, nnp, pnp, ppp, npp, nz, lightColor);       // +Z front
        AddThermoacousticQuadCw(st, pnn, nnn, npn, ppn, -nz, shadowColor);     // -Z back
        AddThermoacousticQuadCw(st, pnp, pnn, ppn, ppp, nx, lightColor);       // +X right
        AddThermoacousticQuadCw(st, nnn, nnp, npp, npn, -nx, shadowColor);     // -X left
    }

    private static ToolMicroVoxel[] BuildLinearMotorHousingMicroVoxels() => new[]
    {
        // Acoustic vibration-damped obsidian & forged-steel base plinth
        new ToolMicroVoxel(new SVector3(0.0f, 0.12f, 0.0f), new SVector3(1.04f, 0.24f, 1.32f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockObsidian),
        new ToolMicroVoxel(new SVector3(0.0f, 0.32f, 0.0f), new SVector3(0.84f, 0.18f, 1.12f), VoxelToolModelGenerator.SteelBody, MaterialId.MetalSteel),
        // Dual linear-motor electromagnetic stator yokes flanking the oscillating shuttle
        new ToolMicroVoxel(new SVector3(-0.30f, 0.68f, -0.18f), new SVector3(0.18f, 0.56f, 0.48f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.30f, 0.68f, -0.18f), new SVector3(0.18f, 0.56f, 0.48f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 0.98f, -0.18f), new SVector3(0.76f, 0.14f, 0.48f), VoxelToolModelGenerator.SteelHighlight, MaterialId.MetalSteel),
        // Copper hot-aftercooler heat-rejection manifold saddle
        new ToolMicroVoxel(new SVector3(0.0f, 0.50f, 0.22f), new SVector3(0.54f, 0.22f, 0.22f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.0f, 0.46f, 0.66f), new SVector3(0.36f, 0.18f, 0.36f), 0xFF7BE8FFu, MaterialId.SolidIce)
    };
}
