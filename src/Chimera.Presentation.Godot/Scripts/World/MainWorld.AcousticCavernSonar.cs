using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CoreAcousticSnapshotFrame = Chimera.Core.Physics.AcousticSonarSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="AcousticCavernSonarEngine"/>.
/// Couples multi-ray airborne/fluid/rockborne P-wave acoustic cavern echolocation to
/// <see cref="VoxelWorld"/> and <see cref="Chimera.Core.Voxels.SubterraneanFogOfWarEngine"/>,
/// consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders a procedural
/// <see cref="VoxelToolMeshBuilder"/> + CW-wound <see cref="ArrayMesh"/> acoustic horn/transducer array
/// and tomograph echo beacons (<see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh)
/// with <see cref="Label3D"/> telemetry, exposes <see cref="GetAcousticCavernSonarDebugLine"/> for F3,
/// and handles <c>/cavesonar [status|ping|place [x y z]|range &lt;m&gt;|freq &lt;kHz&gt;|auto [on|off]|clear]</c>.
/// </summary>
public partial class MainWorld
{
    private const int MaxCavernSonarEchoMarkers = 48;

    private enum CavernSonarCommandKind : byte
    {
        Place = 0,
        Ping = 1,
        SetRange = 2,
        SetFrequency = 3,
        SetAutoPing = 4,
        Clear = 5
    }

    private readonly record struct CavernSonarCommandRequest(
        CavernSonarCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatValue,
        bool BoolValue,
        bool HasExplicitPosition);

    private readonly object _acousticCavernSonarLock = new();
    private AcousticCavernSonarEngine? _acousticCavernSonarEngine;
    private readonly AcousticSonarSnapshotBuffer _acousticCavernSonarFallbackSnapshot = new();
    private readonly ConcurrentQueue<CavernSonarCommandRequest> _pendingCavernSonarRequests = new();
    private bool _acousticCavernSonarInitialized;

    private Node3D? _acousticCavernSonarRoot;
    private ArrayMesh? _sonarChassisVoxelMesh;
    private ArrayMesh? _sonarAcousticHornMesh;
    private ArrayMesh? _sonarEchoBeaconMesh;

    private StandardMaterial3D? _sonarEchoMatVoid;
    private StandardMaterial3D? _sonarEchoMatOre;
    private StandardMaterial3D? _sonarEchoMatCrystal;
    private StandardMaterial3D? _sonarEchoMatFluid;
    private StandardMaterial3D? _sonarEchoMatRock;

    private readonly Node3D?[] _cavernSonarNodeRoots = new Node3D?[AcousticCavernSonarEngine.MaxSonarNodes];
    private readonly MeshInstance3D?[] _cavernSonarChassisMeshes = new MeshInstance3D?[AcousticCavernSonarEngine.MaxSonarNodes];
    private readonly MeshInstance3D?[] _cavernSonarHornMeshes = new MeshInstance3D?[AcousticCavernSonarEngine.MaxSonarNodes];
    private readonly StandardMaterial3D?[] _cavernSonarHornMaterials = new StandardMaterial3D?[AcousticCavernSonarEngine.MaxSonarNodes];
    private readonly Label3D?[] _cavernSonarLabels = new Label3D?[AcousticCavernSonarEngine.MaxSonarNodes];
    private readonly MeshInstance3D?[] _cavernSonarEchoMarkers = new MeshInstance3D?[MaxCavernSonarEchoMarkers];
    private ulong _lastCavernSonarLabelTick = ulong.MaxValue;

    /// <summary>Latest lock-free double-buffered snapshot of the acoustic cavern sonar network.</summary>
    public AcousticSonarSnapshotBuffer LatestAcousticCavernSonarSnapshot =>
        _acousticCavernSonarEngine?.SnapshotBuffer.Current ?? _acousticCavernSonarFallbackSnapshot;

    /// <summary>
    /// Initializes <see cref="AcousticCavernSonarEngine"/> on procedural terrain near the shelter
    /// and publishes baseline telemetry. Hook for <c>MainWorld.Startup.cs</c>.
    /// </summary>
    public void InitAcousticCavernSonar()
    {
        SVector3 anchor = ResolveProceduralCavernSonarAnchor(_shelterCenterPos.X - 7.5f, _shelterCenterPos.Z + 6.5f);

        lock (_acousticCavernSonarLock)
        {
            _acousticCavernSonarEngine ??= new AcousticCavernSonarEngine();
            _acousticCavernSonarEngine.Reset();
            _acousticCavernSonarEngine.RegisterNode(
                anchor,
                AcousticCavernSonarEngine.DefaultPingFrequencyHz,
                AcousticCavernSonarEngine.DefaultMaxRangeMeters,
                autoPingEnabled: true);
            _acousticCavernSonarEngine.Step(0UL, _voxelWorld, _fogOfWar);
            _acousticCavernSonarInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureAcousticCavernSonarVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureAcousticCavernSonarVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook: drains queued commands, steps 26-ray acoustic pings against
    /// <see cref="VoxelWorld"/> and <see cref="Chimera.Core.Voxels.SubterraneanFogOfWarEngine"/>,
    /// and publishes the lock-free <see cref="DoubleBufferedSnapshot{T}"/>.
    /// Hook for <c>MainWorld.SimulationWorker.cs</c>.
    /// </summary>
    public void StepAcousticCavernSonar(ulong microTick)
    {
        lock (_acousticCavernSonarLock)
        {
            if (!_acousticCavernSonarInitialized || _acousticCavernSonarEngine == null)
            {
                InitAcousticCavernSonar();
            }

            AcousticCavernSonarEngine engine = _acousticCavernSonarEngine!;
            DrainCavernSonarCommandRequestsLocked(engine);
            engine.Step(microTick, _voxelWorld, _fogOfWar);
        }
    }

    /// <summary>
    /// Main-thread render hook: consumes <see cref="LatestAcousticCavernSonarSnapshot"/> lock-free,
    /// animates the procedural <see cref="VoxelToolMeshBuilder"/> + CW <see cref="ArrayMesh"/>
    /// acoustic horn/transducer array and tomograph echo beacons, and refreshes <see cref="Label3D"/>
    /// telemetry. Hook for <c>MainWorld.Process.cs</c>.
    /// </summary>
    public void RenderAcousticCavernSonar()
    {
        AcousticSonarSnapshotBuffer snap = LatestAcousticCavernSonarSnapshot;
        if (!snap.Initialized) return;

        EnsureAcousticCavernSonarVisuals();
        if (_acousticCavernSonarRoot == null) return;

        bool anyVisible = snap.NodeCount > 0 && !_isPaused;
        _acousticCavernSonarRoot.Visible = anyVisible;
        if (!anyVisible) return;

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastCavernSonarLabelTick != labelBucket;
        if (refreshLabels) _lastCavernSonarLabelTick = labelBucket;

        int nodeCount = Math.Min(snap.NodeCount, AcousticCavernSonarEngine.MaxSonarNodes);
        for (int i = 0; i < nodeCount; i++)
        {
            ref readonly AcousticSonarNode node = ref snap.Nodes[i];
            Node3D? root = _cavernSonarNodeRoots[i];
            MeshInstance3D? horn = _cavernSonarHornMeshes[i];
            StandardMaterial3D? hornMat = _cavernSonarHornMaterials[i];
            Label3D? label = _cavernSonarLabels[i];
            if (root == null || horn == null || hornMat == null || label == null) continue;

            if (!node.IsActive)
            {
                root.Visible = false;
                continue;
            }

            root.Visible = true;
            root.Position = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            // Pulse the acoustic horn emission and micro-diaphragm scale immediately following a ping
            ulong ticksSincePing = snap.Summary.MicroTickIndex >= node.LastPingTick
                ? snap.Summary.MicroTickIndex - node.LastPingTick
                : 999UL;
            float pingDecay = MathF.Exp(-(float)ticksSincePing * 0.14f);
            float pulseScale = 1.0f + (0.06f * pingDecay * MathF.Sin(ticksSincePing * 1.15f));

            horn.Scale = new GVector3(pulseScale, 1.0f, pulseScale);
            float oreGlow = Math.Clamp(node.OreAnomalyScore01, 0.0f, 1.0f);
            hornMat.Emission = new GColor(
                0.15f + (0.75f * oreGlow),
                0.78f - (0.22f * oreGlow),
                0.96f - (0.58f * oreGlow));
            hornMat.EmissionEnergyMultiplier = 0.28f + (2.10f * MathF.Max(pingDecay, oreGlow * 0.65f));

            if (refreshLabels)
            {
                label.Modulate = node.OreHitCount > 0
                    ? new GColor(1.0f, 0.84f, 0.34f)
                    : new GColor(0.44f, 0.94f, 1.0f);
                label.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "SONAR #{0} | {1:F1} kHz | Range {2:F0}m\n" +
                    "ToF {3:F1}ms | Z={4:F2} MRayl | Void {5:F0} m³\n" +
                    "Hits {6} | Ore {7} ({8:P0}) | Crystal {9} | Fluid {10}",
                    node.NodeId,
                    node.PingFrequencyHz * 0.001f,
                    node.MaxRangeMeters,
                    node.MeanEchoTimeOfFlightMs,
                    node.MeanAcousticImpedanceMRayl,
                    node.EstimatedCavernVolumeM3,
                    node.LastRayHitCount,
                    node.OreHitCount,
                    node.OreAnomalyScore01,
                    node.CrystalHitCount,
                    node.FluidHitCount);
            }
        }

        for (int i = nodeCount; i < AcousticCavernSonarEngine.MaxSonarNodes; i++)
        {
            if (_cavernSonarNodeRoots[i] != null) _cavernSonarNodeRoots[i]!.Visible = false;
        }

        // Render tomograph echo beacons from ring buffer (0B steady-state GC)
        int echoCount = Math.Min(snap.EchoCount, AcousticCavernSonarEngine.MaxEchoRingCapacity);
        int stride = echoCount > MaxCavernSonarEchoMarkers
            ? Math.Max(1, (echoCount + MaxCavernSonarEchoMarkers - 1) / MaxCavernSonarEchoMarkers)
            : 1;
        int slot = 0;

        for (int i = 0; i < echoCount && slot < MaxCavernSonarEchoMarkers; i += stride)
        {
            ref readonly AcousticSonarEchoPoint echo = ref snap.EchoPoints[i];
            MeshInstance3D? marker = _cavernSonarEchoMarkers[slot];
            if (marker == null) continue;

            float scale = Math.Clamp(0.45f + (echo.EchoAmplitude01 * 0.85f), 0.35f, 1.30f);
            marker.Visible = true;
            marker.Position = new GVector3(echo.HitPosition.X, echo.HitPosition.Y, echo.HitPosition.Z);
            marker.Scale = new GVector3(scale, scale, scale);
            marker.MaterialOverride = echo.Category switch
            {
                AcousticEchoCategory.OreVein => _sonarEchoMatOre,
                AcousticEchoCategory.CrystalStrata => _sonarEchoMatCrystal,
                AcousticEchoCategory.FluidPocket => _sonarEchoMatFluid,
                AcousticEchoCategory.VoidCavity => _sonarEchoMatVoid,
                _ => _sonarEchoMatRock
            };
            slot++;
        }

        for (int s = slot; s < MaxCavernSonarEchoMarkers; s++)
        {
            if (_cavernSonarEchoMarkers[s] != null) _cavernSonarEchoMarkers[s]!.Visible = false;
        }
    }

    /// <summary>
    /// Builds the single-line <c>F3</c> diagnostics overlay string.
    /// Hook for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetAcousticCavernSonarDebugLine()
    {
        AcousticSonarSnapshotBuffer snap = LatestAcousticCavernSonarSnapshot;
        if (!snap.Initialized)
        {
            return "Cavern Sonar: Offline";
        }

        CoreAcousticSnapshotFrame s = snap.Summary;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Cavern Sonar: Nodes={0} | Pings={1} | Echoes={2} | Void={3:F0} m³ | ToF={4:F1} ms | Z={5:F2} MRayl | Ore={6} (Peak {7:P0}) | Crystal={8} | Fluid={9} | Fog={10} [/cavesonar]",
            s.ActiveNodeCount,
            s.TotalPingsEmitted,
            s.TotalEchoCount,
            s.EstimatedMappedVoidM3,
            s.MeanEchoTimeOfFlightMs,
            s.MeanImpedanceMRayl,
            s.TotalOreAnomalies,
            s.PeakOreAnomalyScore01,
            s.TotalCrystalAnomalies,
            s.TotalFluidPockets,
            s.FogCellsRevealed);
    }

    /// <summary>
    /// Handles <c>/cavesonar [status|ping [J]|place [x y z]|range &lt;m&gt;|freq &lt;kHz&gt;|auto [on|off]|clear]</c>
    /// Command Chat directives (also accepts <c>/acousticsonar</c>).
    /// Hook for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleAcousticCavernSonarCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        string verb = parts[0].ToLowerInvariant();
        if (verb != "/cavesonar" && verb != "cavesonar" &&
            verb != "/acousticsonar" && verb != "acousticsonar")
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

                _pendingCavernSonarRequests.Enqueue(new CavernSonarCommandRequest(
                    CavernSonarCommandKind.Place,
                    0u,
                    targetPos,
                    AcousticCavernSonarEngine.DefaultPingFrequencyHz,
                    BoolValue: true,
                    hasCoords));
                _commandChat?.AddLogMessage("[color=#4dd0e1]📡 Cavern Sonar:[/color] Acoustic transducer array placement queued.");
                TriggerAlertBanner("📡 Acoustic Cavern Sonar Placed", 2.0f, new GColor(0.28f, 0.88f, 1.0f));
                return true;
            }

            case "ping":
            case "emit":
            case "scan":
            {
                float energyJ = parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedJ) &&
                    float.IsFinite(parsedJ)
                    ? Math.Clamp(parsedJ, 1.0f, 500.0f)
                    : AcousticCavernSonarEngine.DefaultPingEnergyJ;

                _pendingCavernSonarRequests.Enqueue(new CavernSonarCommandRequest(
                    CavernSonarCommandKind.Ping,
                    0u,
                    default,
                    energyJ,
                    BoolValue: false,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4dd0e1]📡 Cavern Sonar Ping:[/color] Queued 26-ray acoustic sweep ([b]{0:F1} J[/b]).",
                    energyJ));
                TriggerAlertBanner($"📡 Cavern Sonar Sweep ({energyJ:F0} J)", 2.0f, new GColor(0.28f, 0.90f, 1.0f));
                return true;
            }

            case "range":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float rangeM) ||
                    !float.IsFinite(rangeM))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /cavesonar range <meters>");
                    return true;
                }

                float clamped = Math.Clamp(rangeM, AcousticCavernSonarEngine.MinRangeMeters, AcousticCavernSonarEngine.MaxRangeMetersLimit);
                _pendingCavernSonarRequests.Enqueue(new CavernSonarCommandRequest(
                    CavernSonarCommandKind.SetRange,
                    0u,
                    default,
                    clamped,
                    BoolValue: false,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4dd0e1]📡 Cavern Sonar Range:[/color] Set max range to {0:F1} m.",
                    clamped));
                return true;
            }

            case "freq":
            case "frequency":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float khz) ||
                    !float.IsFinite(khz))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /cavesonar freq <kHz>");
                    return true;
                }

                float hz = Math.Clamp(khz * 1000.0f, AcousticCavernSonarEngine.MinPingFrequencyHz, AcousticCavernSonarEngine.MaxPingFrequencyHz);
                _pendingCavernSonarRequests.Enqueue(new CavernSonarCommandRequest(
                    CavernSonarCommandKind.SetFrequency,
                    0u,
                    default,
                    hz,
                    BoolValue: false,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4dd0e1]📡 Cavern Sonar Frequency:[/color] Tuned transducers to {0:F1} kHz.",
                    hz * 0.001f));
                return true;
            }

            case "auto":
            {
                bool enable = true;
                if (parts.Length >= 3)
                {
                    string arg = parts[2].ToLowerInvariant();
                    enable = arg is "on" or "true" or "1" or "enable";
                }
                else
                {
                    AcousticSonarSnapshotBuffer snap = LatestAcousticCavernSonarSnapshot;
                    enable = snap.NodeCount == 0 || !snap.Nodes[0].AutoPingEnabled;
                }

                _pendingCavernSonarRequests.Enqueue(new CavernSonarCommandRequest(
                    CavernSonarCommandKind.SetAutoPing,
                    0u,
                    default,
                    0.0f,
                    enable,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage($"[color=#4dd0e1]📡 Cavern Sonar Auto-Ping:[/color] {(enable ? "Enabled" : "Disabled")}.");
                return true;
            }

            case "clear":
            case "reset":
                _pendingCavernSonarRequests.Enqueue(new CavernSonarCommandRequest(
                    CavernSonarCommandKind.Clear,
                    0u,
                    default,
                    0.0f,
                    BoolValue: false,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage("[color=#90caf9]↺ Cavern Sonar:[/color] Echo tomography ring cleared.");
                return true;

            case "status":
            default:
            {
                AcousticSonarSnapshotBuffer snap = LatestAcousticCavernSonarSnapshot;
                if (!snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]📡 Cavern Sonar:[/color] Not yet initialized.");
                    return true;
                }

                CoreAcousticSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4dd0e1]📡 Acoustic Cavern Sonar ({0} active, {1} pings):[/color] " +
                    "Echoes={2} | Void={3:F0} m³ | MeanToF={4:F1} ms | MeanZ={5:F2} MRayl | " +
                    "Ore={6} (Peak {7:P0}) | Crystal={8} | Fluid={9} | FogRevealed={10}",
                    s.ActiveNodeCount,
                    s.TotalPingsEmitted,
                    s.TotalEchoCount,
                    s.EstimatedMappedVoidM3,
                    s.MeanEchoTimeOfFlightMs,
                    s.MeanImpedanceMRayl,
                    s.TotalOreAnomalies,
                    s.PeakOreAnomalyScore01,
                    s.TotalCrystalAnomalies,
                    s.TotalFluidPockets,
                    s.FogCellsRevealed));

                int limit = Math.Min(snap.NodeCount, 4);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly AcousticSonarNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • S#{0} @ ({1:F1},{2:F1},{3:F1}): {4:F1} kHz | Near={5:F1}m | Void={6:F0} m³ | ToF={7:F1} ms | Ore={8} | Crystal={9}",
                        n.NodeId, n.Position.X, n.Position.Y, n.Position.Z,
                        n.PingFrequencyHz * 0.001f, n.NearestWallDistanceM, n.EstimatedCavernVolumeM3,
                        n.MeanEchoTimeOfFlightMs, n.OreHitCount, n.CrystalHitCount));
                }
                return true;
            }
        }
    }

    private SVector3 ResolveProceduralCavernSonarAnchor(float targetX, float targetZ)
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

    private void DrainCavernSonarCommandRequestsLocked(AcousticCavernSonarEngine engine)
    {
        while (_pendingCavernSonarRequests.TryDequeue(out CavernSonarCommandRequest req))
        {
            switch (req.Kind)
            {
                case CavernSonarCommandKind.Place:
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
                        placePos = ResolveProceduralCavernSonarAnchor(heroPos.X + 2.0f, heroPos.Z - 2.0f);
                    }

                    uint id = engine.RegisterNode(
                        placePos,
                        AcousticCavernSonarEngine.DefaultPingFrequencyHz,
                        AcousticCavernSonarEngine.DefaultMaxRangeMeters,
                        autoPingEnabled: true);
                    if (id > 0u)
                    {
                        engine.PingNode(id, AcousticCavernSonarEngine.DefaultPingEnergyJ);
                        if (_voxelWorld != null)
                        {
                            int bx = (int)MathF.Floor(placePos.X);
                            int by = (int)MathF.Floor(placePos.Y);
                            int bz = (int)MathF.Floor(placePos.Z);
                            _voxelWorld.SetVoxel(bx, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.RockBasalt));
                            RequestRemesh(RemeshWriter.Construction);
                        }
                    }
                    break;
                }

                case CavernSonarCommandKind.Ping:
                    engine.PingAll(req.FloatValue);
                    break;

                case CavernSonarCommandKind.SetRange:
                {
                    ReadOnlySpan<AcousticSonarNode> nodes = engine.Nodes;
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        engine.SetMaxRange(nodes[i].NodeId, req.FloatValue);
                    }
                    break;
                }

                case CavernSonarCommandKind.SetFrequency:
                {
                    ReadOnlySpan<AcousticSonarNode> nodes = engine.Nodes;
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        engine.SetPingFrequency(nodes[i].NodeId, req.FloatValue);
                    }
                    break;
                }

                case CavernSonarCommandKind.SetAutoPing:
                {
                    ReadOnlySpan<AcousticSonarNode> nodes = engine.Nodes;
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        engine.SetAutoPing(nodes[i].NodeId, req.BoolValue);
                    }
                    break;
                }

                case CavernSonarCommandKind.Clear:
                    engine.ClearEchoes();
                    break;
            }
        }
    }

    private void EnsureAcousticCavernSonarVisuals()
    {
        if (_acousticCavernSonarRoot != null && IsInstanceValid(_acousticCavernSonarRoot)) return;
        if (!IsInsideTree()) return;

        _acousticCavernSonarRoot = new Node3D { Name = "AcousticCavernSonarRoot", Visible = false };
        AddChild(_acousticCavernSonarRoot);

        _sonarChassisVoxelMesh ??= BuildSculptedSonarChassisMesh();
        _sonarAcousticHornMesh ??= BuildProceduralAcousticHornArrayMesh();
        _sonarEchoBeaconMesh ??= BuildProceduralOctaEchoBeaconMesh();

        _sonarEchoMatVoid ??= CreateSonarEchoMaterial(new GColor(0.22f, 0.88f, 0.96f), 0.70f);
        _sonarEchoMatOre ??= CreateSonarEchoMaterial(new GColor(1.00f, 0.76f, 0.20f), 1.65f);
        _sonarEchoMatCrystal ??= CreateSonarEchoMaterial(new GColor(0.76f, 0.42f, 1.00f), 1.50f);
        _sonarEchoMatFluid ??= CreateSonarEchoMaterial(new GColor(0.24f, 0.56f, 1.00f), 1.05f);
        _sonarEchoMatRock ??= CreateSonarEchoMaterial(new GColor(0.56f, 0.64f, 0.72f), 0.35f);

        for (int i = 0; i < AcousticCavernSonarEngine.MaxSonarNodes; i++)
        {
            var unitRoot = new Node3D { Name = $"CavernSonarNode_{i}", Visible = false };
            var chassisMesh = new MeshInstance3D
            {
                Name = $"SonarChassis_{i}",
                Mesh = _sonarChassisVoxelMesh
            };

            var hornMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new GColor(0.18f, 0.82f, 0.96f),
                EmissionEnergyMultiplier = 0.35f,
                Metallic = 0.55f,
                Roughness = 0.28f,
                CullMode = BaseMaterial3D.CullModeEnum.Back,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
            };
            var hornMesh = new MeshInstance3D
            {
                Name = $"AcousticHornArray_{i}",
                Mesh = _sonarAcousticHornMesh,
                MaterialOverride = hornMat
            };

            var label = new Label3D
            {
                Name = $"SonarTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 2.05f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 24,
                OutlineSize = 5,
                NoDepthTest = false
            };

            unitRoot.AddChild(chassisMesh);
            unitRoot.AddChild(hornMesh);
            unitRoot.AddChild(label);
            _acousticCavernSonarRoot.AddChild(unitRoot);

            _cavernSonarNodeRoots[i] = unitRoot;
            _cavernSonarChassisMeshes[i] = chassisMesh;
            _cavernSonarHornMeshes[i] = hornMesh;
            _cavernSonarHornMaterials[i] = hornMat;
            _cavernSonarLabels[i] = label;
        }

        for (int i = 0; i < MaxCavernSonarEchoMarkers; i++)
        {
            var marker = new MeshInstance3D
            {
                Name = $"SonarEchoBeacon_{i}",
                Mesh = _sonarEchoBeaconMesh,
                MaterialOverride = _sonarEchoMatRock,
                Visible = false
            };
            _acousticCavernSonarRoot.AddChild(marker);
            _cavernSonarEchoMarkers[i] = marker;
        }
    }

    private static StandardMaterial3D CreateSonarEchoMaterial(GColor col, float emissionEnergy) => new()
    {
        AlbedoColor = col,
        VertexColorUseAsAlbedo = true,
        EmissionEnabled = true,
        Emission = col,
        EmissionEnergyMultiplier = emissionEnergy,
        Metallic = 0.20f,
        Roughness = 0.30f,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
    };

    /// <summary>
    /// Builds a sculpted micro-voxel basalt-and-brass acoustic transducer tripod chassis via
    /// <see cref="VoxelToolMeshBuilder"/> (strict CW winding, <see cref="BaseMaterial3D.CullModeEnum.Back"/>).
    /// </summary>
    private static ArrayMesh BuildSculptedSonarChassisMesh()
    {
        const uint basaltDark = 0xFF343A46;
        const uint brassPlate = 0xFFC89B3C;
        const uint copperCoil = 0xFFD06B3B;

        var voxels = new ToolMicroVoxel[]
        {
            // Grounding plinth & central mast
            new(new SVector3(0.0f, 0.08f, 0.0f), new SVector3(0.68f, 0.16f, 0.68f), basaltDark, MaterialId.RockBasalt),
            new(new SVector3(0.0f, 0.22f, 0.0f), new SVector3(0.46f, 0.12f, 0.46f), brassPlate, MaterialId.MetalBrass),
            new(new SVector3(0.0f, 0.56f, 0.0f), new SVector3(0.18f, 0.56f, 0.18f), basaltDark, MaterialId.RockBasalt),
            new(new SVector3(0.0f, 0.90f, 0.0f), new SVector3(0.30f, 0.14f, 0.30f), copperCoil, MaterialId.MetalCopper),
            // Four corner stabilizer struts
            new(new SVector3( 0.24f, 0.26f,  0.24f), new SVector3(0.10f, 0.20f, 0.10f), brassPlate, MaterialId.MetalBrass),
            new(new SVector3(-0.24f, 0.26f,  0.24f), new SVector3(0.10f, 0.20f, 0.10f), brassPlate, MaterialId.MetalBrass),
            new(new SVector3( 0.24f, 0.26f, -0.24f), new SVector3(0.10f, 0.20f, 0.10f), brassPlate, MaterialId.MetalBrass),
            new(new SVector3(-0.24f, 0.26f, -0.24f), new SVector3(0.10f, 0.20f, 0.10f), brassPlate, MaterialId.MetalBrass)
        };

        return VoxelToolMeshBuilder.BuildMesh(voxels);
    }

    /// <summary>
    /// Procedurally constructs a 4-way flared octagonal acoustic horn &amp; piezoelectric transducer
    /// array with strict Godot 4 Clockwise (CW) front-facing winding and <see cref="BaseMaterial3D.CullModeEnum.Back"/>.
    /// Zero BoxMesh/SphereMesh/CylinderMesh mockups.
    /// </summary>
    private static ArrayMesh BuildProceduralAcousticHornArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor brassOuter = new(0.84f, 0.64f, 0.28f);
        GColor brassRim = new(0.96f, 0.80f, 0.42f);
        GColor crystalCore = new(0.36f, 0.90f, 1.00f);

        // Central quartz-piezo omnidirectional acoustic resonator dome cap
        AddFlaredOctagonHornCw(
            st,
            origin: new GVector3(0.0f, 0.96f, 0.0f),
            axisDir: GVector3.Up,
            throatRadius: 0.13f,
            mouthRadius: 0.24f,
            length: 0.24f,
            bodyCol: crystalCore,
            rimCol: new GColor(0.70f, 0.98f, 1.0f));

        // Four horizontal directional acoustic horn bells at 90-degree azimuth intervals
        for (int h = 0; h < 4; h++)
        {
            float angle = h * (MathF.Tau / 4.0f);
            GVector3 dir = new(MathF.Cos(angle), 0.12f, MathF.Sin(angle));
            GVector3 hornOrigin = new GVector3(MathF.Cos(angle) * 0.12f, 0.92f, MathF.Sin(angle) * 0.12f);
            AddFlaredOctagonHornCw(
                st,
                origin: hornOrigin,
                axisDir: dir.Normalized(),
                throatRadius: 0.075f,
                mouthRadius: 0.21f,
                length: 0.34f,
                bodyCol: brassOuter,
                rimCol: brassRim);
        }

        return st.Commit();
    }

    private static void AddFlaredOctagonHornCw(
        SurfaceTool st,
        GVector3 origin,
        GVector3 axisDir,
        float throatRadius,
        float mouthRadius,
        float length,
        GColor bodyCol,
        GColor rimCol)
    {
        const int sides = 8;
        GVector3 fwd = axisDir.Normalized();
        GVector3 refVec = MathF.Abs(fwd.Y) < 0.9f ? GVector3.Up : GVector3.Forward;
        GVector3 tangent = fwd.Cross(refVec).Normalized();
        GVector3 bitangent = fwd.Cross(tangent).Normalized();

        GVector3 mouthCenter = origin + (fwd * length);
        GVector3 innerThroatCenter = origin + (fwd * (length * 0.35f));
        float innerMouthRadius = mouthRadius * 0.84f;

        for (int i = 0; i < sides; i++)
        {
            float a0 = i * (MathF.Tau / sides);
            float a1 = (i + 1) * (MathF.Tau / sides);
            float midA = (a0 + a1) * 0.5f;

            GVector3 d0 = (tangent * MathF.Cos(a0)) + (bitangent * MathF.Sin(a0));
            GVector3 d1 = (tangent * MathF.Cos(a1)) + (bitangent * MathF.Sin(a1));
            GVector3 radialOut = ((tangent * MathF.Cos(midA)) + (bitangent * MathF.Sin(midA))).Normalized();

            GVector3 t0 = origin + (d0 * throatRadius);
            GVector3 t1 = origin + (d1 * throatRadius);
            GVector3 m0 = mouthCenter + (d0 * mouthRadius);
            GVector3 m1 = mouthCenter + (d1 * mouthRadius);
            GVector3 im0 = mouthCenter + (d0 * innerMouthRadius);
            GVector3 im1 = mouthCenter + (d1 * innerMouthRadius);

            float shade = 0.84f + 0.16f * MathF.Cos(midA - 0.5f);
            GColor wallCol = new(bodyCol.R * shade, bodyCol.G * shade, bodyCol.B * shade, 1.0f);

            // Outer flared horn shell
            EmitAcousticTriCw(st, t0, m0, m1, radialOut, wallCol);
            EmitAcousticTriCw(st, t0, m1, t1, radialOut, wallCol);

            // Front lip rim ring
            EmitAcousticTriCw(st, im0, m0, m1, fwd, rimCol);
            EmitAcousticTriCw(st, im0, m1, im1, fwd, rimCol);

            // Inner acoustic throat cone (outward normal points toward innerThroatCenter / fwd)
            GVector3 innerNormal = (fwd - (radialOut * 0.45f)).Normalized();
            EmitAcousticTriCw(st, innerThroatCenter, im1, im0, innerNormal, bodyCol * 0.58f);

            // Throat rear cap
            EmitAcousticTriCw(st, origin, t1, t0, -fwd, bodyCol * 0.52f);
        }
    }

    /// <summary>
    /// Builds a procedural CW-wound octahedron beacon mesh for 3D cavern tomograph echo points.
    /// </summary>
    private static ArrayMesh BuildProceduralOctaEchoBeaconMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const float r = 0.14f;
        const float h = 0.19f;
        GVector3 top = new(0.0f, h, 0.0f);
        GVector3 bot = new(0.0f, -h, 0.0f);
        GVector3 p0 = new(r, 0.0f, 0.0f);
        GVector3 p1 = new(0.0f, 0.0f, r);
        GVector3 p2 = new(-r, 0.0f, 0.0f);
        GVector3 p3 = new(0.0f, 0.0f, -r);

        GColor topCol = new(1.0f, 1.0f, 1.0f);
        GColor botCol = new(0.72f, 0.72f, 0.72f);

        EmitAcousticTriCw(st, top, p0, p1, new GVector3(1.0f, 1.0f, 1.0f).Normalized(), topCol);
        EmitAcousticTriCw(st, top, p1, p2, new GVector3(-1.0f, 1.0f, 1.0f).Normalized(), topCol);
        EmitAcousticTriCw(st, top, p2, p3, new GVector3(-1.0f, 1.0f, -1.0f).Normalized(), topCol);
        EmitAcousticTriCw(st, top, p3, p0, new GVector3(1.0f, 1.0f, -1.0f).Normalized(), topCol);

        EmitAcousticTriCw(st, bot, p1, p0, new GVector3(1.0f, -1.0f, 1.0f).Normalized(), botCol);
        EmitAcousticTriCw(st, bot, p2, p1, new GVector3(-1.0f, -1.0f, 1.0f).Normalized(), botCol);
        EmitAcousticTriCw(st, bot, p3, p2, new GVector3(-1.0f, -1.0f, -1.0f).Normalized(), botCol);
        EmitAcousticTriCw(st, bot, p0, p3, new GVector3(1.0f, -1.0f, -1.0f).Normalized(), botCol);

        return st.Commit();
    }

    private static void EmitAcousticTriCw(
        SurfaceTool st,
        GVector3 a,
        GVector3 b,
        GVector3 c,
        GVector3 outwardNormal,
        GColor col)
    {
        // Strict Godot 4 Clockwise (CW) front-facing winding: (b - a) x (c - a) points opposite outwardNormal
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.Dot(outwardNormal) > 0.0f)
        {
            (b, c) = (c, b);
        }

        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(c);
    }
}
