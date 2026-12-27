using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz Simulation Bridge for the Tectonic Seismic Grid Engine (<see cref="TectonicSeismicGridEngine"/>).
/// Uses lock-protected Core stepping, lock-free <see cref="DoubleBufferedSnapshot{T}"/> publishing,
/// subtle physical camera micro-tremor on active seismic waves, and procedural CW <see cref="ArrayMesh"/> +
/// <see cref="Label3D"/> seismic epicenter beacon markers (zero BoxMesh/SphereMesh, 0B steady-state GC).
/// </summary>
public partial class MainWorld
{
    private const int MaxSeismicBeaconMarkers = 8;
    private const float SeismicBeaconLifespanTicks = 60.0f * 12.0f; // 12 seconds fadeout
    private const float MaxCameraTremorOffsetMeters = 0.055f;
    private const float MinCameraTremorAccelMs2 = 0.08f;

    private enum TectonicSeismicRequestKind : byte
    {
        InjectImpulse = 0,
        Reset = 1
    }

    private readonly record struct TectonicSeismicRequest(
        TectonicSeismicRequestKind Kind,
        SVector3 WorldPos,
        float EnergyJoules);

    private readonly object _tectonicSeismicLock = new();
    private TectonicSeismicGridEngine? _tectonicSeismicEngine;
    private TectonicSeismicSnapshot[]? _tectonicSeismicPingPong;
    private DoubleBufferedSnapshot<TectonicSeismicSnapshot>? _tectonicSeismicSnapshotBuffer;
    private readonly ConcurrentQueue<TectonicSeismicRequest> _pendingTectonicSeismicRequests = new();
    private int _tectonicSeismicPingPongIdx;
    private bool _tectonicSeismicInitialized;

    // Main-thread procedural seismic beacon pool (zero BoxMesh/SphereMesh; strict CW + CullModeEnum.Back)
    private Node3D? _seismicBeaconRoot;
    private ArrayMesh? _seismicBeaconMesh;
    private StandardMaterial3D? _seismicBeaconMaterial;
    private readonly Node3D?[] _seismicBeaconNodes = new Node3D?[MaxSeismicBeaconMarkers];
    private readonly MeshInstance3D?[] _seismicBeaconMeshes = new MeshInstance3D?[MaxSeismicBeaconMarkers];
    private readonly Label3D?[] _seismicBeaconLabels = new Label3D?[MaxSeismicBeaconMarkers];
    private readonly ulong[] _seismicBeaconLastEventTick = new ulong[MaxSeismicBeaconMarkers];
    private readonly int[] _seismicBeaconLastCaveIns = new int[MaxSeismicBeaconMarkers];
    private bool _seismicCameraTremorActive;

    /// <summary>
    /// Latest lock-free double-buffered snapshot of the tectonic seismic grid simulation.
    /// </summary>
    public TectonicSeismicSnapshot? LatestTectonicSeismicSnapshot =>
        _tectonicSeismicSnapshotBuffer?.Current;

    /// <summary>
    /// Initializes the tectonic seismic grid engine anchored around the procedural world shelter
    /// and publishes the baseline <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void InitTectonicSeismicGrid()
    {
        lock (_tectonicSeismicLock)
        {
            SVector3 gridOrigin = new(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z);
            _tectonicSeismicEngine ??= new TectonicSeismicGridEngine(
                TectonicSeismicGridEngine.DefaultGridSize,
                TectonicSeismicGridEngine.DefaultCellSizeMeters,
                gridOrigin);
            _tectonicSeismicEngine.Reset(gridOrigin);
            _tectonicSeismicEngine.AttachFluxBus(_causalFluxBus);

            if (_tectonicSeismicPingPong == null)
            {
                _tectonicSeismicPingPong = new[]
                {
                    new TectonicSeismicSnapshot(_tectonicSeismicEngine.GridSize, _tectonicSeismicEngine.CellSizeMeters),
                    new TectonicSeismicSnapshot(_tectonicSeismicEngine.GridSize, _tectonicSeismicEngine.CellSizeMeters)
                };
            }

            _tectonicSeismicPingPongIdx = 0;
            _tectonicSeismicEngine.CopySnapshotTo(_tectonicSeismicPingPong[0]);
            _tectonicSeismicSnapshotBuffer ??= new DoubleBufferedSnapshot<TectonicSeismicSnapshot>(_tectonicSeismicPingPong[0]);
            _tectonicSeismicSnapshotBuffer.Publish(_tectonicSeismicPingPong[0]);
            _tectonicSeismicInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureTectonicSeismicVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureTectonicSeismicVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// Queues a crustal seismic impulse from any thread (e.g., blasts, mining impacts, or commands)
    /// to be processed deterministically on the next 60 Hz simulation step.
    /// </summary>
    public void EnqueueTectonicSeismicImpulse(SVector3 worldPos, float energyJoules)
    {
        if (!float.IsFinite(energyJoules) || energyJoules <= 0.0f) return;
        _pendingTectonicSeismicRequests.Enqueue(new TectonicSeismicRequest(
            TectonicSeismicRequestKind.InjectImpulse,
            worldPos,
            energyJoules));
    }

    /// <summary>
    /// Advances the tectonic seismic grid simulation by one discrete 60 Hz tick (<paramref name="microTick"/>),
    /// couples shear fractures to <see cref="VoxelWorld"/> / <c>DfStructuralIntegrityScanner</c>,
    /// and publishes a zero-allocation snapshot into <see cref="LatestTectonicSeismicSnapshot"/>.
    /// </summary>
    public void StepTectonicSeismicGrid(ulong microTick)
    {
        lock (_tectonicSeismicLock)
        {
            if (!_tectonicSeismicInitialized || _tectonicSeismicEngine == null || _tectonicSeismicPingPong == null || _tectonicSeismicSnapshotBuffer == null)
            {
                InitTectonicSeismicGrid();
            }

            TectonicSeismicGridEngine engine = _tectonicSeismicEngine!;
            TectonicSeismicSnapshot[] pingPong = _tectonicSeismicPingPong!;
            DoubleBufferedSnapshot<TectonicSeismicSnapshot> snapshotBuffer = _tectonicSeismicSnapshotBuffer!;

            while (_pendingTectonicSeismicRequests.TryDequeue(out TectonicSeismicRequest req))
            {
                switch (req.Kind)
                {
                    case TectonicSeismicRequestKind.InjectImpulse:
                        engine.InjectCrustalImpulse(req.WorldPos, req.EnergyJoules, microTick);
                        break;
                    case TectonicSeismicRequestKind.Reset:
                        engine.Reset(new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));
                        break;
                }
            }

            engine.Tick(microTick, _voxelWorld, fluxBus: _causalFluxBus);

            _tectonicSeismicPingPongIdx ^= 1;
            TectonicSeismicSnapshot nextSnapshot = pingPong[_tectonicSeismicPingPongIdx];
            engine.CopySnapshotTo(nextSnapshot);
            snapshotBuffer.Publish(nextSnapshot);
        }
    }

    /// <summary>
    /// Godot main-thread render hook: samples <see cref="LatestTectonicSeismicSnapshot"/> lock-free,
    /// applies subtle physical camera micro-tremor during active seismic waves, and updates
    /// procedural CW <see cref="ArrayMesh"/> + <see cref="Label3D"/> seismic epicenter markers.
    /// </summary>
    public void RenderTectonicSeismicGrid()
    {
        TectonicSeismicSnapshot? snap = _tectonicSeismicSnapshotBuffer?.Current;
        if (snap == null) return;

        // 1. Subtle physical camera micro-tremor scaled by local ground acceleration
        Camera3D? cam = _cameraController?.Camera;
        bool isHeroDead = _cameraController?.IsHeroDeadView ?? false;
        if (cam != null && IsInstanceValid(cam))
        {
            Vector3 samplePos = cam.GlobalPosition;
            float localAccel = snap.SampleGroundAcceleration(new SVector3(samplePos.X, samplePos.Y, samplePos.Z));

            if (!isHeroDead && localAccel >= MinCameraTremorAccelMs2)
            {
                float normalizedIntensity = Math.Clamp((localAccel - MinCameraTremorAccelMs2) / 18.0f, 0.0f, 1.0f);
                float amplitude = normalizedIntensity * MaxCameraTremorOffsetMeters;
                float phase = snap.TickIndex * 0.85f;
                cam.HOffset = MathF.Sin(phase * 1.73f) * amplitude;
                cam.VOffset = MathF.Cos(phase * 2.31f) * amplitude * 0.75f;
                _seismicCameraTremorActive = true;
            }
            else if (_seismicCameraTremorActive)
            {
                cam.HOffset = 0.0f;
                cam.VOffset = 0.0f;
                _seismicCameraTremorActive = false;
            }
        }

        // 2. Seismic epicenter beacon markers (Label3D + procedural CW octahedron beacon)
        EnsureTectonicSeismicVisuals();
        if (_seismicBeaconRoot == null) return;

        int eventCount = snap.RecentEventCount;
        bool showAny = eventCount > 0 && !_isPaused;
        _seismicBeaconRoot.Visible = showAny;
        if (!showAny) return;

        int startIdx = Math.Max(0, eventCount - MaxSeismicBeaconMarkers);
        int activeSlot = 0;

        for (int i = eventCount - 1; i >= startIdx && activeSlot < MaxSeismicBeaconMarkers; i--)
        {
            ref readonly SeismicTremorEvent evt = ref snap.RecentEvents[i];
            ulong ageTicks = snap.TickIndex >= evt.TickIndex ? snap.TickIndex - evt.TickIndex : 0;
            if (ageTicks > (ulong)SeismicBeaconLifespanTicks) continue;

            Node3D? slotNode = _seismicBeaconNodes[activeSlot];
            MeshInstance3D? mesh = _seismicBeaconMeshes[activeSlot];
            Label3D? label = _seismicBeaconLabels[activeSlot];
            if (slotNode == null || mesh == null || label == null) continue;

            float life01 = 1.0f - (ageTicks / SeismicBeaconLifespanTicks);
            float pulse = 1.0f + 0.18f * MathF.Sin((snap.TickIndex + (ulong)activeSlot * 7UL) * 0.22f);
            float markerScale = Math.Clamp(0.65f + evt.MagnitudeMw * 0.22f, 0.65f, 1.85f) * life01 * pulse;

            int wx = (int)MathF.Floor(evt.Epicenter.X);
            int wz = (int)MathF.Floor(evt.Epicenter.Z);
            float surfaceY = _stratigraphy != null
                ? _stratigraphy.GetSurfaceElevation(wx, wz) + 2.2f
                : evt.Epicenter.Y + 2.2f;

            slotNode.Visible = true;
            slotNode.Position = new Vector3(evt.Epicenter.X, MathF.Max(evt.Epicenter.Y + 1.5f, surfaceY), evt.Epicenter.Z);

            mesh.Scale = new Vector3(markerScale, markerScale * 1.45f, markerScale);
            mesh.Rotation = new Vector3(0.0f, (snap.TickIndex * 0.04f) + activeSlot, 0.0f);

            if (_seismicBeaconLastEventTick[activeSlot] != evt.TickIndex ||
                _seismicBeaconLastCaveIns[activeSlot] != evt.TriggeredCaveInCount)
            {
                _seismicBeaconLastEventTick[activeSlot] = evt.TickIndex;
                _seismicBeaconLastCaveIns[activeSlot] = evt.TriggeredCaveInCount;
                label.Text = evt.TriggeredCaveInCount > 0
                    ? $"⚡ SEISMIC Mw {evt.MagnitudeMw:F1} | {evt.PeakAcceleration:F1} m/s² | Cave-Ins: {evt.TriggeredCaveInCount}"
                    : $"⚡ SEISMIC Mw {evt.MagnitudeMw:F1} | {evt.PeakAcceleration:F1} m/s²";
            }

            label.Modulate = evt.TriggeredCaveInCount > 0
                ? new Color(1.0f, 0.38f, 0.22f, Math.Clamp(life01 * 1.25f, 0.1f, 1.0f))
                : new Color(1.0f, 0.84f, 0.32f, Math.Clamp(life01 * 1.25f, 0.1f, 1.0f));

            activeSlot++;
        }

        for (int s = activeSlot; s < MaxSeismicBeaconMarkers; s++)
        {
            Node3D? slotNode = _seismicBeaconNodes[s];
            if (slotNode != null) slotNode.Visible = false;
        }
    }

    /// <summary>
    /// Handles <c>/seismic</c> Command Chat directives:
    /// <list type="bullet">
    /// <item><c>/seismic</c> or <c>/seismic status</c>: prints tectonic wave &amp; crustal stress telemetry.</item>
    /// <item><c>/seismic pulse [energyMJ]</c> / <c>impulse</c>: injects a seismic wave impulse at Hero position.</item>
    /// <item><c>/seismic quake [energyMJ]</c> / <c>rupture</c>: injects a high-energy crustal rupture pulse.</item>
    /// <item><c>/seismic reset</c>: clears accumulated shear stress and active waves.</item>
    /// </list>
    /// </summary>
    public bool HandleTectonicSeismicCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        string verb = parts[0].ToLowerInvariant();
        if (verb != "/seismic" && verb != "seismic") return false;

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "pulse":
            case "impulse":
            case "blast":
            {
                float energyMj = parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedMj)
                    ? Math.Clamp(parsedMj, 0.1f, 10_000.0f)
                    : 55.0f;

                Vector3 heroPos = _cameraController?.HeroPosition ?? _shelterCenterPos;
                EnqueueTectonicSeismicImpulse(new SVector3(heroPos.X, heroPos.Y - 2.0f, heroPos.Z), energyMj * 1_000_000.0f);
                _commandChat?.AddLogMessage(
                    $"[color=#ffb74d]⚡ Tectonic Seismic Impulse:[/color] Injected [b]{energyMj:F1} MJ[/b] crustal wave at ({heroPos.X:F1}, {heroPos.Y - 2.0f:F1}, {heroPos.Z:F1}).");
                TriggerAlertBanner($"⚡ Seismic Pulse ({energyMj:F0} MJ)", 2.5f, new Color(1.0f, 0.75f, 0.25f));
                return true;
            }

            case "quake":
            case "rupture":
            {
                float energyMj = parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedMj)
                    ? Math.Clamp(parsedMj, 1.0f, 25_000.0f)
                    : 450.0f;

                Vector3 heroPos = _cameraController?.HeroPosition ?? _shelterCenterPos;
                Vector3 fwd = _cameraController?.Camera != null ? -_cameraController.Camera.GlobalTransform.Basis.Z : Vector3.Forward;
                Vector3 target = heroPos + new Vector3(fwd.X, 0.0f, fwd.Z).Normalized() * 10.0f;
                EnqueueTectonicSeismicImpulse(new SVector3(target.X, target.Y - 4.0f, target.Z), energyMj * 1_000_000.0f);
                _commandChat?.AddLogMessage(
                    $"[color=#ff7043]🌋 Tectonic Crustal Quake:[/color] Triggered [b]{energyMj:F1} MJ[/b] shear rupture ahead of Hero ({target.X:F1}, {target.Y - 4.0f:F1}, {target.Z:F1}).");
                TriggerAlertBanner($"🌋 Tectonic Quake ({energyMj:F0} MJ)", 3.0f, new Color(1.0f, 0.42f, 0.22f));
                return true;
            }

            case "reset":
            case "clear":
                _pendingTectonicSeismicRequests.Enqueue(new TectonicSeismicRequest(TectonicSeismicRequestKind.Reset, SVector3.Zero, 0.0f));
                _commandChat?.AddLogMessage("[color=#90caf9]↺ Tectonic Seismic Grid:[/color] Reset wave amplitudes, shear stress, and tremor log.");
                return true;

            case "status":
            default:
            {
                TectonicSeismicSnapshot? snap = _tectonicSeismicSnapshotBuffer?.Current;
                if (snap == null)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]⚡ Tectonic Seismic Grid:[/color] Not yet initialized.");
                    return true;
                }

                Vector3 heroPos = _cameraController?.HeroPosition ?? _shelterCenterPos;
                float localAccel = snap.SampleGroundAcceleration(new SVector3(heroPos.X, heroPos.Y, heroPos.Z));
                _commandChat?.AddLogMessage(
                    $"[color=#ffd54f]⚡ Tectonic Seismic Grid ({snap.GridSize}x{snap.GridSize} @ {snap.CellSizeMeters:F0}m):[/color] " +
                    $"ActiveCells={snap.ActiveCellCount} | PeakAmp={snap.PeakWaveAmplitude:F3}m | " +
                    $"PeakShear={snap.PeakShearStressPa / 1_000_000.0f:F2} MPa | LocalAccel={localAccel:F2} m/s² ({localAccel / 9.81f:F2}g) | " +
                    $"Tremors={snap.TotalTremorEvents} (Max Mw {snap.MaxMagnitudeMw:F1}) | CaveIns={snap.TotalCaveInsTriggered}");
                return true;
            }
        }
    }

    private void EnsureTectonicSeismicVisuals()
    {
        if (_seismicBeaconRoot != null || !IsInsideTree()) return;

        _seismicBeaconRoot = new Node3D
        {
            Name = "TectonicSeismicBeacons",
            Visible = false
        };
        AddChild(_seismicBeaconRoot);

        _seismicBeaconMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.65f, 0.22f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.45f, 0.14f),
            EmissionEnergyMultiplier = 1.6f,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
        };
        _seismicBeaconMesh = BuildProceduralSeismicBeaconMesh(radius: 0.45f, height: 0.85f);

        for (int i = 0; i < MaxSeismicBeaconMarkers; i++)
        {
            var pivot = new Node3D
            {
                Name = $"SeismicBeacon_{i}",
                Visible = false
            };
            _seismicBeaconRoot.AddChild(pivot);

            var meshInst = new MeshInstance3D
            {
                Name = $"SeismicBeaconMesh_{i}",
                Mesh = _seismicBeaconMesh,
                MaterialOverride = _seismicBeaconMaterial
            };
            pivot.AddChild(meshInst);

            var label = new Label3D
            {
                Name = $"SeismicBeaconLabel_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 36,
                PixelSize = 0.008f,
                OutlineSize = 8,
                Modulate = new Color(1.0f, 0.84f, 0.32f),
                Position = new Vector3(0.0f, 1.35f, 0.0f)
            };
            pivot.AddChild(label);

            _seismicBeaconNodes[i] = pivot;
            _seismicBeaconMeshes[i] = meshInst;
            _seismicBeaconLabels[i] = label;
            _seismicBeaconLastEventTick[i] = ulong.MaxValue;
            _seismicBeaconLastCaveIns[i] = -1;
        }
    }

    private static ArrayMesh BuildProceduralSeismicBeaconMesh(float radius, float height)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Vector3 top = new(0.0f, height, 0.0f);
        Vector3 bot = new(0.0f, -height * 0.65f, 0.0f);
        Vector3 p0 = new(radius, 0.0f, 0.0f);
        Vector3 p1 = new(0.0f, 0.0f, radius);
        Vector3 p2 = new(-radius, 0.0f, 0.0f);
        Vector3 p3 = new(0.0f, 0.0f, -radius);

        Color topColor = new(1.0f, 0.85f, 0.30f);
        Color botColor = new(0.95f, 0.32f, 0.14f);

        EmitSeismicTriCw(st, top, p0, p1, new Vector3(1.0f, 0.6f, 1.0f).Normalized(), topColor);
        EmitSeismicTriCw(st, top, p1, p2, new Vector3(-1.0f, 0.6f, 1.0f).Normalized(), topColor);
        EmitSeismicTriCw(st, top, p2, p3, new Vector3(-1.0f, 0.6f, -1.0f).Normalized(), topColor);
        EmitSeismicTriCw(st, top, p3, p0, new Vector3(1.0f, 0.6f, -1.0f).Normalized(), topColor);

        EmitSeismicTriCw(st, bot, p1, p0, new Vector3(1.0f, -0.6f, 1.0f).Normalized(), botColor);
        EmitSeismicTriCw(st, bot, p2, p1, new Vector3(-1.0f, -0.6f, 1.0f).Normalized(), botColor);
        EmitSeismicTriCw(st, bot, p3, p2, new Vector3(-1.0f, -0.6f, -1.0f).Normalized(), botColor);
        EmitSeismicTriCw(st, bot, p0, p3, new Vector3(1.0f, -0.6f, -1.0f).Normalized(), botColor);

        return st.Commit();
    }

    private static void EmitSeismicTriCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 outwardNormal, Color col)
    {
        Vector3 cross = (b - a).Cross(c - a);
        if (cross.Dot(outwardNormal) > 0.0f)
        {
            (b, c) = (c, b);
        }

        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(c);
    }
}
