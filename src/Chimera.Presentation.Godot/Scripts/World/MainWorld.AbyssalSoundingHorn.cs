using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Threading;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Navigation;
using Chimera.Core.Presentation;
using CoreSonarSnapshot = Chimera.Core.Navigation.AbyssalSoundingHornSnapshotFrame;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="AbyssalSoundingHornCartographyEngine"/>.
/// Couples 3D submerged acoustic raymarching to <see cref="VoxelWorld"/>, publishes lock-free
/// <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders procedural CW <see cref="ArrayMesh"/>
/// bathymetric contour markers + <see cref="Label3D"/> contact telemetry (zero BoxMesh/SphereMesh),
/// and handles <c>/soundinghorn [status|ping|auto|clear]</c>.
/// </summary>
public partial class MainWorld
{
    private const int MaxSonarContourMarkers = 48;
    private const int MaxSonarContactLabels = 4;

    private enum SonarCommandKind : byte
    {
        EmitPing = 0,
        SetAutoPing = 1,
        ToggleAutoPing = 2,
        Clear = 3
    }

    private readonly record struct SonarCommandRequest(SonarCommandKind Kind, bool BoolValue = false);

    /// <summary>
    /// Reference-typed double-buffered snapshot frame wrapping <see cref="CoreSonarSnapshot"/>
    /// and preallocated echo/bathymetry buffers for lock-free 0B-GC Godot presentation.
    /// </summary>
    public sealed class AbyssalSoundingHornSnapshotFrame
    {
        public CoreSonarSnapshot Summary;
        public readonly SoundingHornPingEcho[] Echoes = new SoundingHornPingEcho[AbyssalSoundingHornCartographyEngine.DefaultEchoRingCapacity];
        public readonly float[] BathymetricDepthGrid = new float[AbyssalSoundingHornCartographyEngine.BathymetryCellCount];
        public readonly float[] BathymetricElevationGrid = new float[AbyssalSoundingHornCartographyEngine.BathymetryCellCount];
        public readonly float[] BathymetricReflectivityGrid = new float[AbyssalSoundingHornCartographyEngine.BathymetryCellCount];
        public SVector3 BathymetryGridOrigin;
        public float BathymetryCellSizeMeters;
        public int EchoCount;
        public int SeaLevelY;
        public bool Initialized;
    }

    private readonly object _abyssalSonarLock = new();
    private AbyssalSoundingHornCartographyEngine? _abyssalSonarEngine;
    private readonly AbyssalSoundingHornSnapshotFrame[] _abyssalSonarSnapshotBuffers =
    {
        new AbyssalSoundingHornSnapshotFrame(),
        new AbyssalSoundingHornSnapshotFrame()
    };
    private DoubleBufferedSnapshot<AbyssalSoundingHornSnapshotFrame>? _abyssalSonarSnapshotBuffer;
    private readonly ConcurrentQueue<SonarCommandRequest> _pendingSonarRequests = new();
    private int _abyssalSonarSnapshotBufIdx;
    private bool _abyssalSonarInitialized;

    private float _sonarHeroForwardX;
    private float _sonarHeroForwardY;
    private float _sonarHeroForwardZ = -1.0f;

    // Main-thread procedural CW ArrayMesh contour pool + Label3D telemetry (0B steady-state GC)
    private Node3D? _abyssalSonarRoot;
    private ArrayMesh? _sonarContourMarkerMesh;
    private StandardMaterial3D? _sonarMatLowRefl;
    private StandardMaterial3D? _sonarMatMidRefl;
    private StandardMaterial3D? _sonarMatHighRefl;
    private readonly MeshInstance3D?[] _sonarContourMarkers = new MeshInstance3D?[MaxSonarContourMarkers];
    private readonly Label3D?[] _sonarContactLabels = new Label3D?[MaxSonarContactLabels];
    private Label3D? _sonarTelemetryLabel;
    private ulong _lastRenderedSonarPingTick = ulong.MaxValue;
    private ulong _lastSonarTelemetryLabelTick = ulong.MaxValue;
    private ulong _lastSonarTelemetryPingTick = ulong.MaxValue;

    /// <summary>Latest lock-free snapshot of the abyssal sonar cartography engine.</summary>
    public AbyssalSoundingHornSnapshotFrame LatestAbyssalSoundingHornSnapshot =>
        _abyssalSonarSnapshotBuffer?.Current ?? _abyssalSonarSnapshotBuffers[0];

    /// <summary>
    /// Initializes <see cref="AbyssalSoundingHornCartographyEngine"/> and publishes the baseline
    /// <see cref="DoubleBufferedSnapshot{T}"/> frame.
    /// </summary>
    public void InitAbyssalSoundingHorn()
    {
        SVector3 origin;
        lock (_heroInputLock)
        {
            origin = _heroKinematicBody.Position;
        }
        if (origin.LengthSquared() < 1e-4f)
        {
            origin = new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z);
        }

        int seaLevelY = _config.WaterSeaLevelY != 0 ? _config.WaterSeaLevelY : 56;

        lock (_abyssalSonarLock)
        {
            _abyssalSonarEngine ??= new AbyssalSoundingHornCartographyEngine(
                AbyssalSoundingHornCartographyEngine.DefaultEchoRingCapacity,
                AbyssalSoundingHornCartographyEngine.DefaultMaxRangeMeters,
                AbyssalSoundingHornCartographyEngine.DefaultBathymetryCellSizeMeters,
                seaLevelY);
            _abyssalSonarEngine.Reset(origin, seaLevelY);
            _abyssalSonarEngine.SetAutoPing(true, AbyssalSoundingHornCartographyEngine.DefaultAutoPingIntervalTicks);

            _abyssalSonarSnapshotBufIdx = 0;
            CopySonarEngineToFrame(_abyssalSonarEngine, _abyssalSonarSnapshotBuffers[0]);
            _abyssalSonarSnapshotBuffer ??= new DoubleBufferedSnapshot<AbyssalSoundingHornSnapshotFrame>(_abyssalSonarSnapshotBuffers[0]);
            _abyssalSonarSnapshotBuffer.Publish(_abyssalSonarSnapshotBuffers[0]);
            _abyssalSonarInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureAbyssalSoundingHornVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureAbyssalSoundingHornVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// Advances <see cref="AbyssalSoundingHornCartographyEngine"/> by one 60 Hz tick, drains queued
    /// <c>/soundinghorn</c> commands, raymarches against <see cref="VoxelWorld"/>, and publishes a
    /// zero-allocation snapshot into <see cref="LatestAbyssalSoundingHornSnapshot"/>.
    /// </summary>
    public void StepAbyssalSoundingHorn(ulong microTick)
    {
        SVector3 emitterPos;
        lock (_heroInputLock)
        {
            emitterPos = _heroKinematicBody.Position;
        }
        emitterPos.Y += 1.2f;

        SVector3 forwardDir = new(
            Volatile.Read(ref _sonarHeroForwardX),
            Volatile.Read(ref _sonarHeroForwardY),
            Volatile.Read(ref _sonarHeroForwardZ));
        if (forwardDir.LengthSquared() < 1e-6f)
        {
            forwardDir = new SVector3(0.0f, 0.0f, -1.0f);
        }

        lock (_abyssalSonarLock)
        {
            if (!_abyssalSonarInitialized || _abyssalSonarEngine == null || _abyssalSonarSnapshotBuffer == null)
            {
                InitAbyssalSoundingHorn();
            }

            AbyssalSoundingHornCartographyEngine engine = _abyssalSonarEngine!;
            bool manualPingRequested = false;

            while (_pendingSonarRequests.TryDequeue(out SonarCommandRequest req))
            {
                switch (req.Kind)
                {
                    case SonarCommandKind.EmitPing:
                        manualPingRequested = true;
                        break;
                    case SonarCommandKind.SetAutoPing:
                        engine.SetAutoPing(req.BoolValue, AbyssalSoundingHornCartographyEngine.DefaultAutoPingIntervalTicks);
                        break;
                    case SonarCommandKind.ToggleAutoPing:
                        engine.SetAutoPing(!engine.AutoPingEnabled, AbyssalSoundingHornCartographyEngine.DefaultAutoPingIntervalTicks);
                        break;
                    case SonarCommandKind.Clear:
                        engine.Clear();
                        break;
                }
            }

            if (manualPingRequested)
            {
                engine.AttachFluxBus(_causalFluxBus);
                engine.EmitSonarPing(emitterPos, forwardDir, microTick, _voxelWorld, fluxBus: _causalFluxBus);
            }
            else
            {
                engine.AttachFluxBus(_causalFluxBus);
                engine.Tick(microTick, emitterPos, forwardDir, _voxelWorld, fluxBus: _causalFluxBus);
            }

            _abyssalSonarSnapshotBufIdx ^= 1;
            AbyssalSoundingHornSnapshotFrame nextFrame = _abyssalSonarSnapshotBuffers[_abyssalSonarSnapshotBufIdx];
            CopySonarEngineToFrame(engine, nextFrame);
            _abyssalSonarSnapshotBuffer!.Publish(nextFrame);
        }
    }

    /// <summary>
    /// Godot main-thread render hook: reads <see cref="LatestAbyssalSoundingHornSnapshot"/> lock-free and
    /// renders procedural CW <see cref="ArrayMesh"/> bathymetric contour markers + <see cref="Label3D"/>
    /// sonar depth/contact telemetry (zero BoxMesh/SphereMesh, 0B steady-state GC).
    /// </summary>
    public void RenderAbyssalSoundingHorn()
    {
        Camera3D? cam = _cameraController?.Camera;
        if (cam != null && IsInstanceValid(cam))
        {
            Vector3 fwd = -cam.GlobalTransform.Basis.Z;
            Volatile.Write(ref _sonarHeroForwardX, fwd.X);
            Volatile.Write(ref _sonarHeroForwardY, fwd.Y);
            Volatile.Write(ref _sonarHeroForwardZ, fwd.Z);
        }

        AbyssalSoundingHornSnapshotFrame? snap = _abyssalSonarSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized) return;

        EnsureAbyssalSoundingHornVisuals();
        if (_abyssalSonarRoot == null) return;

        bool hasEchoes = snap.EchoCount > 0 && !_isPaused;
        _abyssalSonarRoot.Visible = hasEchoes || snap.Summary.IsEmitterSubmerged != 0;

        if (!hasEchoes)
        {
            for (int i = 0; i < MaxSonarContourMarkers; i++)
            {
                if (_sonarContourMarkers[i] != null) _sonarContourMarkers[i]!.Visible = false;
            }
            for (int i = 0; i < MaxSonarContactLabels; i++)
            {
                if (_sonarContactLabels[i] != null) _sonarContactLabels[i]!.Visible = false;
            }
        }
        else
        {
            int echoCount = snap.EchoCount;
            int stride = Math.Max(1, (echoCount + MaxSonarContourMarkers - 1) / MaxSonarContourMarkers);
            int markerSlot = 0;

            for (int i = 0; i < echoCount && markerSlot < MaxSonarContourMarkers; i += stride)
            {
                ref readonly SoundingHornPingEcho echo = ref snap.Echoes[i];
                MeshInstance3D? marker = _sonarContourMarkers[markerSlot];
                if (marker == null) continue;

                float strengthScale = Math.Clamp(0.45f + (echo.EchoStrength01 * 0.85f), 0.35f, 1.35f);
                marker.Visible = true;
                marker.Position = new Vector3(echo.HitVoxelPos.X, echo.HitVoxelPos.Y + 0.14f, echo.HitVoxelPos.Z);
                marker.Scale = new Vector3(strengthScale, strengthScale * (0.65f + echo.AcousticReflectivity01 * 0.75f), strengthScale);
                marker.MaterialOverride = echo.AcousticReflectivity01 >= 0.72f
                    ? _sonarMatHighRefl
                    : (echo.AcousticReflectivity01 >= 0.40f ? _sonarMatMidRefl : _sonarMatLowRefl);
                markerSlot++;
            }

            for (int s = markerSlot; s < MaxSonarContourMarkers; s++)
            {
                if (_sonarContourMarkers[s] != null) _sonarContourMarkers[s]!.Visible = false;
            }

            // Label up to MaxSonarContactLabels strongest/nearest contacts on ping refresh
            if (_lastRenderedSonarPingTick != snap.Summary.LastPingTick)
            {
                _lastRenderedSonarPingTick = snap.Summary.LastPingTick;
                int labelStep = Math.Max(1, echoCount / MaxSonarContactLabels);
                int labelSlot = 0;
                for (int i = 0; i < echoCount && labelSlot < MaxSonarContactLabels; i += labelStep)
                {
                    ref readonly SoundingHornPingEcho echo = ref snap.Echoes[i];
                    Label3D? lbl = _sonarContactLabels[labelSlot];
                    if (lbl == null) continue;

                    lbl.Visible = true;
                    lbl.Position = new Vector3(echo.HitVoxelPos.X, echo.HitVoxelPos.Y + 0.95f, echo.HitVoxelPos.Z);
                    lbl.Text = $"{echo.RangeMeters:F1}m | R={echo.AcousticReflectivity01:F2} | {echo.HitMaterialId}";
                    labelSlot++;
                }
                for (int s = labelSlot; s < MaxSonarContactLabels; s++)
                {
                    if (_sonarContactLabels[s] != null) _sonarContactLabels[s]!.Visible = false;
                }
            }
        }

        if (_sonarTelemetryLabel != null)
        {
            _sonarTelemetryLabel.Visible = _abyssalSonarRoot.Visible;
            _sonarTelemetryLabel.Position = new Vector3(
                snap.Summary.EmitterPosition.X,
                snap.Summary.EmitterPosition.Y + 1.35f,
                snap.Summary.EmitterPosition.Z);

            ulong telemetryBucket = snap.Summary.MicroTickIndex / 30UL;
            if (_lastSonarTelemetryLabelTick != telemetryBucket || _lastSonarTelemetryPingTick != snap.Summary.LastPingTick)
            {
                _lastSonarTelemetryLabelTick = telemetryBucket;
                _lastSonarTelemetryPingTick = snap.Summary.LastPingTick;
                MaterialId nearestMat = snap.Summary.NearestMaterialId;
                string nearMat = nearestMat != MaterialId.None
                    ? nearestMat.ToString()
                    : "None";
                _sonarTelemetryLabel.Text =
                    $"SOUNDING c={snap.Summary.LocalSoundSpeedMps:F0}m/s | P={snap.Summary.HydrostaticPressureKpa:F1}kPa | " +
                    $"Depth={snap.Summary.SubmersionDepthMeters:F1}m | Echoes={snap.EchoCount} | " +
                    $"Near={snap.Summary.MinDetectedRangeMeters:F1}m ({nearMat})";
            }
        }
    }

    /// <summary>
    /// Handles <c>/soundinghorn [status|ping|auto|clear]</c> Command Chat directives.
    /// </summary>
    public bool HandleAbyssalSoundingHornCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        string verb = parts[0].ToLowerInvariant();
        if (verb != "/soundinghorn" && verb != "soundinghorn") return false;

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "ping":
            case "emit":
                _pendingSonarRequests.Enqueue(new SonarCommandRequest(SonarCommandKind.EmitPing));
                _commandChat?.AddLogMessage("[color=#4dd0e1]📡 Abyssal Sounding Horn:[/color] Deep-trench sounding sweep queued.");
                TriggerAlertBanner("📡 Abyssal Sounding Horn Blown", 2.0f, new Color(0.25f, 0.85f, 1.0f));
                return true;

            case "auto":
                if (parts.Length >= 3)
                {
                    string arg = parts[2].ToLowerInvariant();
                    bool enable = arg is "on" or "true" or "1" or "enable";
                    _pendingSonarRequests.Enqueue(new SonarCommandRequest(SonarCommandKind.SetAutoPing, enable));
                    _commandChat?.AddLogMessage($"[color=#4dd0e1]📡 Abyssal Sounding Auto-Call:[/color] {(enable ? "Enabled" : "Disabled")}.");
                }
                else
                {
                    _pendingSonarRequests.Enqueue(new SonarCommandRequest(SonarCommandKind.ToggleAutoPing));
                    _commandChat?.AddLogMessage("[color=#4dd0e1]📡 Abyssal Sounding Auto-Call:[/color] Toggled.");
                }
                return true;

            case "clear":
            case "reset":
                _pendingSonarRequests.Enqueue(new SonarCommandRequest(SonarCommandKind.Clear));
                _lastRenderedSonarPingTick = ulong.MaxValue;
                _lastSonarTelemetryLabelTick = ulong.MaxValue;
                _lastSonarTelemetryPingTick = ulong.MaxValue;
                _commandChat?.AddLogMessage("[color=#90caf9]↺ Abyssal Sounding Horn:[/color] Cleared echo ring & 32x32 sea-floor depth grid.");
                return true;

            case "status":
            default:
            {
                AbyssalSoundingHornSnapshotFrame snap = LatestAbyssalSoundingHornSnapshot;
                if (!snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]📡 Abyssal Sounding Horn:[/color] Not yet initialized.");
                    return true;
                }

                CoreSonarSnapshot s = snap.Summary;
                _commandChat?.AddLogMessage(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "[color=#4dd0e1]📡 Abyssal Sounding Cartography (32x32 @ {0:F0}m):[/color] " +
                        "Submerged={1} | Depth={2:F1}m | Speed={3:F1} m/s | P={4:F1} kPa | " +
                        "Echoes={5} | SoundingCells={6}/1024 | MeanDepth={7:F1}m | " +
                        "Nearest={8:F1}m ({9}) | Auto={10} | Calls={11}",
                        snap.BathymetryCellSizeMeters,
                        s.IsEmitterSubmerged != 0 ? "Yes" : "No",
                        s.SubmersionDepthMeters,
                        s.LocalSoundSpeedMps,
                        s.HydrostaticPressureKpa,
                        snap.EchoCount,
                        s.ValidBathymetryCellCount,
                        s.MeanBathymetricDepthMeters,
                        s.MinDetectedRangeMeters,
                        s.NearestMaterialId,
                        s.AutoPingEnabled != 0 ? "On" : "Off",
                        s.TotalPingsEmitted));
                return true;
            }
        }
    }

    private static void CopySonarEngineToFrame(AbyssalSoundingHornCartographyEngine engine, AbyssalSoundingHornSnapshotFrame frame)
    {
        frame.Summary = engine.LatestFrame;
        frame.EchoCount = engine.CopyEchoesTo(frame.Echoes);
        engine.CopyBathymetricDepthGridTo(frame.BathymetricDepthGrid);
        engine.CopyBathymetricElevationGridTo(frame.BathymetricElevationGrid);
        engine.CopyBathymetricReflectivityGridTo(frame.BathymetricReflectivityGrid);
        frame.BathymetryGridOrigin = engine.BathymetryOrigin;
        frame.BathymetryCellSizeMeters = engine.BathymetryCellSizeMeters;
        frame.SeaLevelY = engine.SeaLevelY;
        frame.Initialized = true;
    }

    private void EnsureAbyssalSoundingHornVisuals()
    {
        if (_abyssalSonarRoot != null || !IsInsideTree()) return;
        _abyssalSonarRoot = new Node3D { Name = "AbyssalSoundingHornCartography", Visible = false };
        AddChild(_abyssalSonarRoot);

        _sonarMatLowRefl = CreateSonarMarkerMaterial(new Color(0.18f, 0.72f, 0.96f), new Color(0.12f, 0.55f, 0.88f));
        _sonarMatMidRefl = CreateSonarMarkerMaterial(new Color(0.24f, 0.92f, 0.74f), new Color(0.14f, 0.78f, 0.60f));
        _sonarMatHighRefl = CreateSonarMarkerMaterial(new Color(1.00f, 0.82f, 0.28f), new Color(0.95f, 0.62f, 0.16f));
        _sonarContourMarkerMesh = BuildProceduralEchoContourMarkerMesh(radius: 0.34f, height: 0.52f);

        for (int i = 0; i < MaxSonarContourMarkers; i++)
        {
            var meshInst = new MeshInstance3D { Name = $"SonarContourMarker_{i}", Mesh = _sonarContourMarkerMesh, MaterialOverride = _sonarMatMidRefl, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
            _abyssalSonarRoot.AddChild(meshInst);
            _sonarContourMarkers[i] = meshInst;
        }
        for (int i = 0; i < MaxSonarContactLabels; i++)
        {
            var lbl = new Label3D { Name = $"SonarContactLabel_{i}", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 28, PixelSize = 0.007f, OutlineSize = 6, NoDepthTest = true, Modulate = new Color(0.55f, 0.95f, 1.0f), Visible = false };
            _abyssalSonarRoot.AddChild(lbl);
            _sonarContactLabels[i] = lbl;
        }
        _sonarTelemetryLabel = new Label3D { Name = "SonarTelemetryLabel", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 32, PixelSize = 0.0075f, OutlineSize = 8, NoDepthTest = true, Modulate = new Color(0.35f, 0.94f, 1.0f), Visible = false };
        _abyssalSonarRoot.AddChild(_sonarTelemetryLabel);
    }

    private static StandardMaterial3D CreateSonarMarkerMaterial(Color albedo, Color emission) => new()
    {
        AlbedoColor = albedo, EmissionEnabled = true, Emission = emission, EmissionEnergyMultiplier = 1.4f,
        VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Back, DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
    };

    private static ArrayMesh BuildProceduralEchoContourMarkerMesh(float radius, float height)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 top = new(0.0f, height, 0.0f), bot = new(0.0f, -height * 0.45f, 0.0f);
        Vector3 p0 = new(radius, 0.0f, 0.0f), p1 = new(0.0f, 0.0f, radius), p2 = new(-radius, 0.0f, 0.0f), p3 = new(0.0f, 0.0f, -radius);
        Color topCol = new(0.85f, 0.98f, 1.0f), botCol = new(0.28f, 0.68f, 0.92f);

        EmitSonarTriCw(st, top, p0, p1, new Vector3(1.0f, 0.65f, 1.0f).Normalized(), topCol);
        EmitSonarTriCw(st, top, p1, p2, new Vector3(-1.0f, 0.65f, 1.0f).Normalized(), topCol);
        EmitSonarTriCw(st, top, p2, p3, new Vector3(-1.0f, 0.65f, -1.0f).Normalized(), topCol);
        EmitSonarTriCw(st, top, p3, p0, new Vector3(1.0f, 0.65f, -1.0f).Normalized(), topCol);
        EmitSonarTriCw(st, bot, p1, p0, new Vector3(1.0f, -0.65f, 1.0f).Normalized(), botCol);
        EmitSonarTriCw(st, bot, p2, p1, new Vector3(-1.0f, -0.65f, 1.0f).Normalized(), botCol);
        EmitSonarTriCw(st, bot, p3, p2, new Vector3(-1.0f, -0.65f, -1.0f).Normalized(), botCol);
        EmitSonarTriCw(st, bot, p0, p3, new Vector3(1.0f, -0.65f, -1.0f).Normalized(), botCol);
        return st.Commit();
    }

    private static void EmitSonarTriCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 outwardNormal, Color col)
    {
        if ((b - a).Cross(c - a).Dot(outwardNormal) > 0.0f) (b, c) = (c, b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(c);
    }
}
