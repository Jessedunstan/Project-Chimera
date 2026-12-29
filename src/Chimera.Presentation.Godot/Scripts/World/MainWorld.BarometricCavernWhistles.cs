using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CoreWhistleSnapshotFrame = Chimera.Core.Physics.BarometricWhistleSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="BarometricCavernWhistleEngine"/>.
/// Couples Helmholtz/organ-pipe cavern whistle bulkheads to <see cref="VoxelWorld"/> sealed cavities,
/// <see cref="Chimera.Core.Macro.Atmosphere.AtmosphericWeatherEngine"/> /
/// <see cref="Chimera.Core.Macro.Atmosphere.DfAtmosphericWeatherEngine"/> barometric fronts,
/// <see cref="EarthPulseLoomEngine"/> crustal strain precursors, and <see cref="Chimera.Core.Simulation.CausalFluxBus"/>;
/// consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry; renders a sculpted
/// <see cref="VoxelToolMeshBuilder"/> stepped organ-pipe resonator flue and procedural CW
/// <see cref="ArrayMesh"/> pressure baffle &amp; fipple labium (<see cref="BaseMaterial3D.CullModeEnum.Back"/>,
/// zero BoxMesh/SphereMesh/CylinderMesh) with <see cref="Label3D"/> telemetry;
/// exposes <see cref="GetBarometricCavernWhistlesDebugLine"/> for F3; and handles
/// <c>/whistle [status|place [x y z]|surge [hPa]|area &lt;m2&gt;|vol &lt;m3&gt;|reset|clear]</c>.
/// </summary>
public partial class MainWorld
{
    private enum WhistleCommandKind : byte
    {
        Place = 0,
        Surge = 1,
        SetArea = 2,
        SetVolume = 3,
        Reset = 4,
        Clear = 5
    }

    private readonly record struct WhistleCommandRequest(
        WhistleCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatValue,
        bool HasExplicitPosition);

    private readonly object _barometricWhistleLock = new();
    private BarometricCavernWhistleEngine? _barometricWhistleEngine;
    private readonly BarometricWhistleSnapshotBuffer _barometricWhistleFallbackSnapshot = new();
    private readonly ConcurrentQueue<WhistleCommandRequest> _pendingWhistleRequests = new();
    private bool _barometricWhistlesInitialized;

    private Node3D? _barometricWhistlesRoot;
    private ArrayMesh? _whistleFlueVoxelMesh;
    private ArrayMesh? _whistlePressureBaffleMesh;
    private ArrayMesh? _whistleDraftVaneMesh;

    private readonly Node3D?[] _whistleNodeRoots = new Node3D?[BarometricCavernWhistleEngine.MaxWhistles];
    private readonly MeshInstance3D?[] _whistleFlueMeshes = new MeshInstance3D?[BarometricCavernWhistleEngine.MaxWhistles];
    private readonly MeshInstance3D?[] _whistleBaffleMeshes = new MeshInstance3D?[BarometricCavernWhistleEngine.MaxWhistles];
    private readonly MeshInstance3D?[] _whistleVaneMeshes = new MeshInstance3D?[BarometricCavernWhistleEngine.MaxWhistles];
    private readonly StandardMaterial3D?[] _whistleBaffleMaterials = new StandardMaterial3D?[BarometricCavernWhistleEngine.MaxWhistles];
    private readonly Label3D?[] _whistleTelemetryLabels = new Label3D?[BarometricCavernWhistleEngine.MaxWhistles];
    private ulong _lastWhistleLabelTick = ulong.MaxValue;

    /// <summary>Latest lock-free double-buffered snapshot of the barometric cavern whistle network.</summary>
    public BarometricWhistleSnapshotBuffer LatestBarometricWhistleSnapshot =>
        _barometricWhistleEngine?.SnapshotBuffer.Current ?? _barometricWhistleFallbackSnapshot;

    /// <summary>
    /// Initializes <see cref="BarometricCavernWhistleEngine"/> on procedural terrain near the shelter
    /// and publishes baseline telemetry. Hook for <c>MainWorld.Startup.cs</c>.
    /// </summary>
    public void InitBarometricCavernWhistles()
    {
        SVector3 anchor = ResolveProceduralBarometricWhistleAnchor(_shelterCenterPos.X - 10.5f, _shelterCenterPos.Z - 7.5f);

        lock (_barometricWhistleLock)
        {
            _barometricWhistleEngine ??= new BarometricCavernWhistleEngine();
            _barometricWhistleEngine.Reset();
            _barometricWhistleEngine.AttachFluxBus(_causalFluxBus);
            _barometricWhistleEngine.RegisterWhistle(
                anchor,
                BarometricCavernWhistleEngine.DefaultOrificeAreaM2,
                BarometricCavernWhistleEngine.DefaultCavernVolumeM3,
                BarometricCavernWhistleEngine.DefaultNeckLengthM);
            _barometricWhistleEngine.Step(
                0UL,
                _voxelWorld,
                _orographicWeatherEngine,
                _weatherEngine,
                _tectonicSeismicEngine,
                _causalFluxBus);
            _barometricWhistlesInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureBarometricWhistleVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureBarometricWhistleVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook: drains queued commands, steps Helmholtz/Bernoulli/Strouhal
    /// cavern whistle acoustics against <see cref="VoxelWorld"/>, weather, seismic grid, and
    /// <see cref="Chimera.Core.Simulation.CausalFluxBus"/>, and publishes <see cref="DoubleBufferedSnapshot{T}"/>.
    /// Hook for <c>MainWorld.SimulationWorker.cs</c>.
    /// </summary>
    public void StepBarometricCavernWhistles(ulong microTick)
    {
        lock (_barometricWhistleLock)
        {
            if (!_barometricWhistlesInitialized || _barometricWhistleEngine == null)
            {
                InitBarometricCavernWhistles();
            }

            BarometricCavernWhistleEngine engine = _barometricWhistleEngine!;
            DrainWhistleCommandRequestsLocked(engine);
            engine.Step(
                microTick,
                _voxelWorld,
                _orographicWeatherEngine,
                _weatherEngine,
                _tectonicSeismicEngine,
                _causalFluxBus);
        }
    }

    /// <summary>
    /// Main-thread render hook: consumes <see cref="LatestBarometricWhistleSnapshot"/> lock-free,
    /// animates the sculpted <see cref="VoxelToolMeshBuilder"/> stepped organ-pipe flue, CW-wound
    /// pressure baffle, and draft vane, and refreshes <see cref="Label3D"/> telemetry.
    /// Hook for <c>MainWorld.Process.cs</c>.
    /// </summary>
    public void RenderBarometricCavernWhistles()
    {
        BarometricWhistleSnapshotBuffer snap = LatestBarometricWhistleSnapshot;
        if (!snap.Initialized) return;

        EnsureBarometricWhistleVisuals();
        if (_barometricWhistlesRoot == null) return;

        bool anyVisible = snap.NodeCount > 0 && !_isPaused;
        _barometricWhistlesRoot.Visible = anyVisible;
        if (!anyVisible) return;

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastWhistleLabelTick != labelBucket;
        if (refreshLabels) _lastWhistleLabelTick = labelBucket;

        int count = Math.Min(snap.NodeCount, BarometricCavernWhistleEngine.MaxWhistles);
        for (int i = 0; i < count; i++)
        {
            ref readonly BarometricWhistleNode node = ref snap.Nodes[i];
            Node3D? root = _whistleNodeRoots[i];
            MeshInstance3D? baffle = _whistleBaffleMeshes[i];
            MeshInstance3D? vane = _whistleVaneMeshes[i];
            StandardMaterial3D? baffleMat = _whistleBaffleMaterials[i];
            Label3D? label = _whistleTelemetryLabels[i];
            if (root == null || baffle == null || vane == null || baffleMat == null || label == null) continue;

            if (!node.IsActive)
            {
                root.Visible = false;
                continue;
            }

            root.Visible = true;
            root.Position = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            // Animate pressure baffle breathing & draft vane deflection proportional to airflow & resonance
            float timeSec = snap.Summary.MicroTickIndex * BarometricCavernWhistleEngine.FixedDeltaTime;
            float draftNorm = Math.Clamp(MathF.Abs(node.DraftVelocityMps) / 35.0f, 0.0f, 1.0f);
            float toneNorm = Math.Clamp((node.ToneIntensityDb - 40.0f) / 70.0f, 0.0f, 1.0f);
            float oscPhase = timeSec * MathF.Min(node.HelmholtzFreqHz * MathF.Tau, 48.0f);
            float vibAmp = (0.015f + (0.055f * node.ResonanceMatch01)) * toneNorm;
            float baffleScaleY = 1.0f + (vibAmp * MathF.Sin(oscPhase));

            baffle.Scale = new GVector3(1.0f + (vibAmp * 0.45f), baffleScaleY, 1.0f + (vibAmp * 0.45f));

            float draftSign = node.DraftVelocityMps >= 0.0f ? 1.0f : -1.0f;
            float vaneTiltRad = draftSign * (0.06f + (0.52f * draftNorm)) +
                                (0.09f * toneNorm * MathF.Sin(oscPhase * 0.5f));
            vane.Rotation = new GVector3(vaneTiltRad, (i * 0.4f) + (0.15f * draftNorm * MathF.Cos(timeSec * 2.2f)), 0.0f);

            // Alert-tier emissive tint on the resonator fipple baffle
            GColor alertColor = ResolveAlertColor(node.AlertLevel, node.IsThroatObstructed);
            baffleMat.Emission = alertColor;
            baffleMat.EmissionEnergyMultiplier = node.IsThroatObstructed
                ? 0.08f
                : 0.20f + (2.40f * MathF.Max(toneNorm, MathF.Max(node.StormWarning01, node.SeismicPrecursor01)));

            if (refreshLabels)
            {
                label.Modulate = alertColor;
                string stateTag = node.IsThroatObstructed
                    ? "SEALED/BLOCKED"
                    : node.AlertLevel.ToString().ToUpperInvariant();
                label.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "WHISTLE #{0} [{1}] | {2:F1} dB\n" +
                    "f0={3:F1} Hz | Shed={4:F1} Hz | Match {5:P0}\n" +
                    "dP={6:F0} Pa | Draft {7:F1} m/s | Seal {8:P0}\n" +
                    "Storm {9:P0} | Earth-Tremor {10:P0} | Vol {11:F0} m³",
                    node.NodeId,
                    stateTag,
                    node.ToneIntensityDb,
                    node.HelmholtzFreqHz,
                    node.StrouhalSheddingHz,
                    node.ResonanceMatch01,
                    node.PressureDeltaPa,
                    node.DraftVelocityMps,
                    node.EnclosureSeal01,
                    node.StormWarning01,
                    node.SeismicPrecursor01,
                    node.CavernVolumeM3);
            }
        }

        for (int i = count; i < BarometricCavernWhistleEngine.MaxWhistles; i++)
        {
            if (_whistleNodeRoots[i] != null) _whistleNodeRoots[i]!.Visible = false;
        }
    }

    /// <summary>
    /// Builds the single-line <c>F3</c> diagnostics overlay string.
    /// Hook for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetBarometricCavernWhistlesDebugLine()
    {
        BarometricWhistleSnapshotBuffer snap = LatestBarometricWhistleSnapshot;
        if (!snap.Initialized)
        {
            return "Baro Whistles: Offline";
        }

        CoreWhistleSnapshotFrame s = snap.Summary;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Baro Whistles: Active={0} ({1}) | Peak={2:F1} dB | f0={3:F1} Hz | dP={4:F0} Pa | Draft={5:F1} m/s | Seal={6:P0} | Storm={7:P0} | Earth-Tremor={8:P0} | Shock={9} [/whistle]",
            s.ActiveWhistleCount,
            s.NetworkAlertLevel,
            s.PeakToneIntensityDb,
            s.MeanHelmholtzFreqHz,
            s.PeakPressureDeltaPa,
            s.PeakDraftVelocityMps,
            s.MeanEnclosureSeal01,
            s.PeakStormWarning01,
            s.PeakSeismicPrecursor01,
            s.TotalShockwavesEmitted);
    }

    /// <summary>
    /// Handles <c>/whistle [status|place [x y z]|surge [hPa]|area &lt;m2&gt;|vol &lt;m3&gt;|reset|clear]</c>
    /// Command Chat directives (also accepts <c>/barowhistle</c>).
    /// Hook for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleBarometricCavernWhistlesCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        string verb = parts[0].ToLowerInvariant();
        if (verb != "/whistle" && verb != "whistle" &&
            verb != "/barowhistle" && verb != "barowhistle")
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

                _pendingWhistleRequests.Enqueue(new WhistleCommandRequest(
                    WhistleCommandKind.Place,
                    0u,
                    targetPos,
                    BarometricCavernWhistleEngine.DefaultOrificeAreaM2,
                    hasCoords));
                _commandChat?.AddLogMessage("[color=#4dd0e1]🌬️ Cavern Draft Whistle:[/color] Great organ-pipe air horn placement queued.");
                TriggerAlertBanner("🌬️ Cavern Draft Whistle Placed", 2.0f, new GColor(0.32f, 0.88f, 0.96f));
                return true;
            }

            case "surge":
            case "storm":
            case "drop":
            {
                float deltaHpa = parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedHpa) &&
                    float.IsFinite(parsedHpa)
                    ? Math.Clamp(parsedHpa, -200.0f, 200.0f)
                    : -24.0f;

                float deltaPa = deltaHpa * 100.0f;
                _pendingWhistleRequests.Enqueue(new WhistleCommandRequest(
                    WhistleCommandKind.Surge,
                    0u,
                    default,
                    deltaPa,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#ffca28]🌬️ Barometric Surge:[/color] Queued [b]{0:+0.0;-0.0;0.0} hPa[/b] ({1:+0;-0;0} Pa) pressure front across cavern whistles.",
                    deltaHpa,
                    deltaPa));
                TriggerAlertBanner($"🌬️ Barometric Surge ({deltaHpa:+0.0;-0.0;0.0} hPa)", 2.2f, new GColor(1.0f, 0.78f, 0.24f));
                return true;
            }

            case "area":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float areaM2) ||
                    !float.IsFinite(areaM2))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /whistle area <m2>");
                    return true;
                }

                float clamped = Math.Clamp(areaM2, BarometricCavernWhistleEngine.MinOrificeAreaM2, BarometricCavernWhistleEngine.MaxOrificeAreaM2);
                _pendingWhistleRequests.Enqueue(new WhistleCommandRequest(
                    WhistleCommandKind.SetArea,
                    0u,
                    default,
                    clamped,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4dd0e1]🌬️ Barometric Whistle Throat:[/color] Set orifice area to {0:F3} m².",
                    clamped));
                return true;
            }

            case "vol":
            case "volume":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float volM3) ||
                    !float.IsFinite(volM3))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /whistle vol <m3>");
                    return true;
                }

                float clamped = Math.Clamp(volM3, BarometricCavernWhistleEngine.MinCavernVolumeM3, BarometricCavernWhistleEngine.MaxCavernVolumeM3);
                _pendingWhistleRequests.Enqueue(new WhistleCommandRequest(
                    WhistleCommandKind.SetVolume,
                    0u,
                    default,
                    clamped,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4dd0e1]🌬️ Barometric Whistle Chamber:[/color] Set cavern resonator volume to {0:F1} m³.",
                    clamped));
                return true;
            }

            case "reset":
                _pendingWhistleRequests.Enqueue(new WhistleCommandRequest(
                    WhistleCommandKind.Reset, 0u, default, 0.0f, HasExplicitPosition: false));
                _commandChat?.AddLogMessage("[color=#90caf9]↺ Barometric Whistles:[/color] Pressure surges and acoustic oscillation reset.");
                return true;

            case "clear":
                _pendingWhistleRequests.Enqueue(new WhistleCommandRequest(
                    WhistleCommandKind.Clear, 0u, default, 0.0f, HasExplicitPosition: false));
                _commandChat?.AddLogMessage("[color=#90caf9]↺ Barometric Whistles:[/color] Network cleared and re-anchored near shelter.");
                return true;

            case "status":
            default:
            {
                BarometricWhistleSnapshotBuffer snap = LatestBarometricWhistleSnapshot;
                if (!snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🌬️ Barometric Whistles:[/color] Not yet initialized.");
                    return true;
                }

                CoreWhistleSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#4dd0e1]🌬️ Barometric Cavern Whistles ({0} active, Alert={1}):[/color] " +
                    "Peak={2:F1} dB | Mean f0={3:F1} Hz | Peak dP={4:F0} Pa | Draft={5:F1} m/s | " +
                    "Seal={6:P0} | Storm={7:P0} | Earth-Tremor={8:P0} | Shockwaves={9}",
                    s.ActiveWhistleCount,
                    s.NetworkAlertLevel,
                    s.PeakToneIntensityDb,
                    s.MeanHelmholtzFreqHz,
                    s.PeakPressureDeltaPa,
                    s.PeakDraftVelocityMps,
                    s.MeanEnclosureSeal01,
                    s.PeakStormWarning01,
                    s.PeakSeismicPrecursor01,
                    s.TotalShockwavesEmitted));

                int limit = Math.Min(snap.NodeCount, 4);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly BarometricWhistleNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • W#{0} @ ({1:F1},{2:F1},{3:F1}) [{4}]: {5:F1} dB | f0={6:F1} Hz | dP={7:F0} Pa | v={8:F1} m/s | Seal={9:P0}",
                        n.NodeId, n.Position.X, n.Position.Y, n.Position.Z,
                        n.IsThroatObstructed ? "BLOCKED" : n.AlertLevel.ToString(),
                        n.ToneIntensityDb, n.HelmholtzFreqHz, n.PressureDeltaPa, n.DraftVelocityMps, n.EnclosureSeal01));
                }
                return true;
            }
        }
    }

    private SVector3 ResolveProceduralBarometricWhistleAnchor(float targetX, float targetZ)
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

    private void DrainWhistleCommandRequestsLocked(BarometricCavernWhistleEngine engine)
    {
        while (_pendingWhistleRequests.TryDequeue(out WhistleCommandRequest req))
        {
            switch (req.Kind)
            {
                case WhistleCommandKind.Place:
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
                        placePos = ResolveProceduralBarometricWhistleAnchor(heroPos.X + 2.5f, heroPos.Z + 1.5f);
                    }

                    uint id = engine.RegisterWhistle(
                        placePos,
                        BarometricCavernWhistleEngine.DefaultOrificeAreaM2,
                        BarometricCavernWhistleEngine.DefaultCavernVolumeM3,
                        BarometricCavernWhistleEngine.DefaultNeckLengthM);
                    if (id > 0u && _voxelWorld != null)
                    {
                        int bx = (int)MathF.Floor(placePos.X);
                        int by = (int)MathF.Floor(placePos.Y);
                        int bz = (int)MathF.Floor(placePos.Z);
                        _voxelWorld.SetVoxel(bx, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.RockBasalt));
                        RequestRemesh(RemeshWriter.Construction);
                    }
                    break;
                }

                case WhistleCommandKind.Surge:
                    engine.InjectPressureSurgeAll(req.FloatValue);
                    if (_orographicWeatherEngine != null && req.FloatValue < 0.0f)
                    {
                        _orographicWeatherEngine.InjectLowPressureFront(
                            _orographicWeatherEngine.DimX / 2,
                            _orographicWeatherEngine.DimZ / 2,
                            MathF.Min(80.0f, MathF.Abs(req.FloatValue) * 0.01f),
                            0.35f);
                    }
                    break;

                case WhistleCommandKind.SetArea:
                {
                    ReadOnlySpan<BarometricWhistleNode> nodes = engine.Nodes;
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        engine.SetOrificeArea(nodes[i].NodeId, req.FloatValue);
                    }
                    break;
                }

                case WhistleCommandKind.SetVolume:
                {
                    ReadOnlySpan<BarometricWhistleNode> nodes = engine.Nodes;
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        engine.SetCavernVolume(nodes[i].NodeId, req.FloatValue);
                    }
                    break;
                }

                case WhistleCommandKind.Reset:
                    engine.ResetAcousticState();
                    break;

                case WhistleCommandKind.Clear:
                {
                    SVector3 anchor = ResolveProceduralBarometricWhistleAnchor(_shelterCenterPos.X - 10.5f, _shelterCenterPos.Z - 7.5f);
                    engine.Reset();
                    engine.AttachFluxBus(_causalFluxBus);
                    engine.RegisterWhistle(anchor);
                    break;
                }
            }
        }
    }

    private void EnsureBarometricWhistleVisuals()
    {
        if (_barometricWhistlesRoot != null && IsInstanceValid(_barometricWhistlesRoot)) return;
        if (!IsInsideTree()) return;

        _barometricWhistlesRoot = new Node3D { Name = "BarometricCavernWhistlesRoot", Visible = false };
        AddChild(_barometricWhistlesRoot);

        _whistleFlueVoxelMesh ??= BuildSculptedOrganPipeFlueMesh();
        _whistlePressureBaffleMesh ??= BuildProceduralPressureBaffleMesh();
        _whistleDraftVaneMesh ??= BuildProceduralDraftVaneMesh();

        for (int i = 0; i < BarometricCavernWhistleEngine.MaxWhistles; i++)
        {
            var unitRoot = new Node3D { Name = $"BarometricWhistle_{i}", Visible = false };
            var flueMesh = new MeshInstance3D
            {
                Name = $"OrganPipeFlue_{i}",
                Mesh = _whistleFlueVoxelMesh
            };

            var baffleMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new GColor(0.22f, 0.84f, 0.96f),
                EmissionEnergyMultiplier = 0.25f,
                Metallic = 0.62f,
                Roughness = 0.26f,
                CullMode = BaseMaterial3D.CullModeEnum.Back,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
            };
            var baffleMesh = new MeshInstance3D
            {
                Name = $"PressureBaffle_{i}",
                Mesh = _whistlePressureBaffleMesh,
                MaterialOverride = baffleMat
            };

            var vaneMesh = new MeshInstance3D
            {
                Name = $"DraftVane_{i}",
                Mesh = _whistleDraftVaneMesh,
                Position = new GVector3(0.0f, 1.48f, 0.0f),
                MaterialOverride = baffleMat
            };

            var label = new Label3D
            {
                Name = $"WhistleTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 2.30f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 23,
                OutlineSize = 5,
                NoDepthTest = false
            };

            unitRoot.AddChild(flueMesh);
            unitRoot.AddChild(baffleMesh);
            unitRoot.AddChild(vaneMesh);
            unitRoot.AddChild(label);
            _barometricWhistlesRoot.AddChild(unitRoot);

            _whistleNodeRoots[i] = unitRoot;
            _whistleFlueMeshes[i] = flueMesh;
            _whistleBaffleMeshes[i] = baffleMesh;
            _whistleVaneMeshes[i] = vaneMesh;
            _whistleBaffleMaterials[i] = baffleMat;
            _whistleTelemetryLabels[i] = label;
        }
    }

    private static GColor ResolveAlertColor(BarometricAlertLevel level, bool obstructed)
    {
        if (obstructed) return new GColor(0.55f, 0.62f, 0.68f);
        return level switch
        {
            BarometricAlertLevel.CriticalSurge => new GColor(1.00f, 0.26f, 0.22f),
            BarometricAlertLevel.SeismicPrecursor => new GColor(0.96f, 0.36f, 0.88f),
            BarometricAlertLevel.StormFront => new GColor(1.00f, 0.76f, 0.20f),
            BarometricAlertLevel.DraftAdvisory => new GColor(0.45f, 0.96f, 0.72f),
            _ => new GColor(0.32f, 0.86f, 0.98f)
        };
    }

    /// <summary>
    /// Builds a stepped micro-voxel basalt, bronze, and brass organ-pipe resonator flue &amp; bulkhead plinth
    /// via <see cref="VoxelToolMeshBuilder"/> (strict CW winding, <see cref="BaseMaterial3D.CullModeEnum.Back"/>).
    /// </summary>
    private static ArrayMesh BuildSculptedOrganPipeFlueMesh()
    {
        const uint basaltPlinth = 0xFF343B47;
        const uint bronzePipe = 0xFFAA7238;
        const uint brassCollar = 0xFFD4A446;
        const uint copperLip = 0xFFD46A3C;

        var voxels = new ToolMicroVoxel[]
        {
            // Sealed bulkhead mounting plinth & windbox manifold
            new(new SVector3( 0.00f, 0.08f,  0.00f), new SVector3(0.76f, 0.16f, 0.76f), basaltPlinth, MaterialId.RockBasalt),
            new(new SVector3( 0.00f, 0.22f,  0.00f), new SVector3(0.54f, 0.12f, 0.54f), bronzePipe, MaterialId.MetalBronze),
            // Stepped tri-pipe Helmholtz organ-pipe flues (low, mid, high harmonic bores)
            new(new SVector3(-0.14f, 0.74f,  0.00f), new SVector3(0.18f, 0.92f, 0.18f), bronzePipe, MaterialId.MetalBronze),
            new(new SVector3( 0.08f, 0.62f,  0.10f), new SVector3(0.15f, 0.68f, 0.15f), brassCollar, MaterialId.MetalBrass),
            new(new SVector3( 0.12f, 0.50f, -0.11f), new SVector3(0.13f, 0.44f, 0.13f), copperLip, MaterialId.MetalCopper),
            // Brass pressure-equalization bracing collars & fipple throat lip
            new(new SVector3(-0.14f, 0.56f,  0.00f), new SVector3(0.24f, 0.07f, 0.24f), brassCollar, MaterialId.MetalBrass),
            new(new SVector3(-0.14f, 1.08f,  0.00f), new SVector3(0.24f, 0.08f, 0.24f), copperLip, MaterialId.MetalCopper),
            new(new SVector3( 0.08f, 0.88f,  0.10f), new SVector3(0.20f, 0.07f, 0.20f), copperLip, MaterialId.MetalCopper)
        };

        return VoxelToolMeshBuilder.BuildMesh(voxels);
    }

    /// <summary>
    /// Procedurally constructs a flared octagonal Helmholtz pressure baffle &amp; fipple acoustic
    /// labium cone with strict Godot 4 Clockwise (CW) winding and <see cref="BaseMaterial3D.CullModeEnum.Back"/>.
    /// Zero BoxMesh/SphereMesh/CylinderMesh mockups.
    /// </summary>
    private static ArrayMesh BuildProceduralPressureBaffleMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor brassBell = new(0.86f, 0.68f, 0.30f);
        GColor copperLip = new(0.92f, 0.50f, 0.28f);

        // Primary Helmholtz resonator bell above the main bass organ pipe
        AddOctagonalBaffleBellCw(
            st,
            origin: new GVector3(-0.14f, 1.14f, 0.0f),
            axisDir: GVector3.Up,
            throatRadius: 0.09f,
            mouthRadius: 0.25f,
            length: 0.32f,
            bodyCol: brassBell,
            rimCol: copperLip);

        // Secondary high-harmonic fipple bell
        AddOctagonalBaffleBellCw(
            st,
            origin: new GVector3(0.08f, 0.92f, 0.10f),
            axisDir: new GVector3(0.15f, 1.0f, 0.15f).Normalized(),
            throatRadius: 0.065f,
            mouthRadius: 0.16f,
            length: 0.22f,
            bodyCol: copperLip,
            rimCol: brassBell);

        return st.Commit();
    }

    /// <summary>
    /// Procedurally constructs a CW-wound pivoted brass airflow draft vane &amp; counterweight needle.
    /// </summary>
    private static ArrayMesh BuildProceduralDraftVaneMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor vaneGold = new(0.96f, 0.82f, 0.38f);
        GColor vaneEdge = new(0.76f, 0.56f, 0.24f);

        // Double-tapered aerodynamic indicator fin along +Z / -Z
        GVector3 nose = new(0.0f, 0.0f, 0.28f);
        GVector3 tail = new(0.0f, 0.0f, -0.22f);
        GVector3 top = new(0.0f, 0.09f, 0.0f);
        GVector3 bot = new(0.0f, -0.04f, 0.0f);
        GVector3 left = new(-0.045f, 0.0f, 0.0f);
        GVector3 right = new(0.045f, 0.0f, 0.0f);

        EmitWhistleTriCw(st, nose, top, right, new GVector3(1.0f, 1.0f, 0.5f).Normalized(), vaneGold);
        EmitWhistleTriCw(st, nose, left, top, new GVector3(-1.0f, 1.0f, 0.5f).Normalized(), vaneGold);
        EmitWhistleTriCw(st, nose, right, bot, new GVector3(1.0f, -1.0f, 0.5f).Normalized(), vaneEdge);
        EmitWhistleTriCw(st, nose, bot, left, new GVector3(-1.0f, -1.0f, 0.5f).Normalized(), vaneEdge);

        EmitWhistleTriCw(st, tail, right, top, new GVector3(1.0f, 1.0f, -0.5f).Normalized(), vaneGold);
        EmitWhistleTriCw(st, tail, top, left, new GVector3(-1.0f, 1.0f, -0.5f).Normalized(), vaneGold);
        EmitWhistleTriCw(st, tail, bot, right, new GVector3(1.0f, -1.0f, -0.5f).Normalized(), vaneEdge);
        EmitWhistleTriCw(st, tail, left, bot, new GVector3(-1.0f, -1.0f, -0.5f).Normalized(), vaneEdge);

        return st.Commit();
    }

    private static void AddOctagonalBaffleBellCw(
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
        GVector3 innerThroatCenter = origin + (fwd * (length * 0.30f));
        float innerMouthRadius = mouthRadius * 0.82f;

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

            float shade = 0.85f + (0.15f * MathF.Cos(midA - 0.5f));
            GColor wallCol = new(bodyCol.R * shade, bodyCol.G * shade, bodyCol.B * shade, 1.0f);

            EmitWhistleTriCw(st, t0, m0, m1, radialOut, wallCol);
            EmitWhistleTriCw(st, t0, m1, t1, radialOut, wallCol);

            EmitWhistleTriCw(st, im0, m0, m1, fwd, rimCol);
            EmitWhistleTriCw(st, im0, m1, im1, fwd, rimCol);

            GVector3 innerNormal = (fwd - (radialOut * 0.45f)).Normalized();
            EmitWhistleTriCw(st, innerThroatCenter, im1, im0, innerNormal, bodyCol * 0.56f);
            EmitWhistleTriCw(st, origin, t1, t0, -fwd, bodyCol * 0.50f);
        }
    }

    private static void EmitWhistleTriCw(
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
