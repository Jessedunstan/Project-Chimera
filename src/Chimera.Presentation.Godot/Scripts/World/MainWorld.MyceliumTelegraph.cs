using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Presentation;
using CoreMyceliumSnapshot = Chimera.Core.Ecology.MyceliumTelegraphSnapshotFrame;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="FungalMyceliumTelegraphEngine"/>.
/// Publishes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders procedural CW
/// <see cref="ArrayMesh"/> bioluminescent fungal relay caps (<c>CullModeEnum.Back</c>),
/// <see cref="ImmediateMesh"/> bio-electric pulse filaments, and <see cref="Label3D"/> mV/moisture
/// telemetry, and handles <c>/mycelium [status|plant|pulse|clear]</c>.
/// </summary>
public partial class MainWorld
{
    private const int MaxMyceliumNodeVisuals = FungalMyceliumTelegraphEngine.MaxNodes;
    private const int MaxMyceliumNodeLabels = 8;

    private enum MyceliumCommandKind : byte { Plant = 0, Pulse = 1, Clear = 2 }

    private readonly record struct MyceliumCommandRequest(
        MyceliumCommandKind Kind,
        SVector3 Position = default,
        float AmplitudeMv = 55.0f,
        ushort PayloadCode = 101,
        bool SporeChamber = false);

    /// <summary>
    /// Reference-typed double-buffered snapshot frame wrapping <see cref="CoreMyceliumSnapshot"/>
    /// and preallocated node/wave arrays for lock-free 0B-GC Godot presentation.
    /// </summary>
    public sealed class MyceliumTelegraphSnapshotFrame
    {
        public CoreMyceliumSnapshot Summary;
        public readonly MyceliumRelayNode[] Nodes = new MyceliumRelayNode[FungalMyceliumTelegraphEngine.MaxNodes];
        public readonly MyceliumImpulseWave[] Waves = new MyceliumImpulseWave[FungalMyceliumTelegraphEngine.MaxWaves];
        public int NodeCount;
        public int WaveCount;
        public float HyphaRangeMeters;
        public bool Initialized;
    }

    private readonly object _myceliumTelegraphLock = new();
    private FungalMyceliumTelegraphEngine? _myceliumTelegraphEngine;
    private readonly MyceliumTelegraphSnapshotFrame[] _myceliumSnapshotBuffers = { new(), new() };
    private DoubleBufferedSnapshot<MyceliumTelegraphSnapshotFrame>? _myceliumSnapshotBuffer;
    private readonly ConcurrentQueue<MyceliumCommandRequest> _pendingMyceliumRequests = new();
    private int _myceliumSnapshotBufIdx;
    private bool _myceliumTelegraphInitialized;

    private Node3D? _myceliumRoot;
    private ArrayMesh? _myceliumCapMesh;
    private StandardMaterial3D? _myceliumMatResting;
    private StandardMaterial3D? _myceliumMatMoist;
    private StandardMaterial3D? _myceliumMatFiring;
    private StandardMaterial3D? _myceliumLineMaterial;
    private ImmediateMesh? _myceliumHyphaImmediateMesh;
    private MeshInstance3D? _myceliumHyphaMeshInstance;
    private readonly MeshInstance3D?[] _myceliumNodeVisuals = new MeshInstance3D?[MaxMyceliumNodeVisuals];
    private readonly Label3D?[] _myceliumNodeLabels = new Label3D?[MaxMyceliumNodeLabels];
    private Label3D? _myceliumSummaryLabel;
    private ulong _lastMyceliumLabelBucket = ulong.MaxValue;
    private int _lastMyceliumLabelWaveCount = -1;
    private int _lastMyceliumLabelNodeCount = -1;

    /// <summary>Latest lock-free snapshot of the fungal mycelium telegraph network.</summary>
    public MyceliumTelegraphSnapshotFrame LatestMyceliumTelegraphSnapshot =>
        _myceliumSnapshotBuffer?.Current ?? _myceliumSnapshotBuffers[0];

    /// <summary>Initializes <see cref="FungalMyceliumTelegraphEngine"/> and publishes the baseline snapshot.</summary>
    public void InitMyceliumTelegraph()
    {
        SVector3 anchor = ResolveHeroOrShelterAnchor();
        lock (_myceliumTelegraphLock)
        {
            _myceliumTelegraphEngine ??= new FungalMyceliumTelegraphEngine();
            _myceliumTelegraphEngine.Clear();
            _myceliumTelegraphEngine.AttachFluxBus(_causalFluxBus);

            ulong rng = _config.Seed ^ 0x9E3779B97F4A7C15UL;
            if (rng == 0) rng = 0xD1B54A32D192ED03UL;
            const int initialRingCount = 5;
            for (int i = 0; i < initialRingCount; i++)
            {
                rng ^= rng << 13; rng ^= rng >> 7; rng ^= rng << 17;
                float jitter = ((rng & 0xFF) / 255.0f - 0.5f) * 1.8f;
                float angle = (i / (float)initialRingCount) * MathF.PI * 2.0f + ((rng >> 8) & 0xFF) / 255.0f * 0.45f;
                float radius = 6.5f + ((rng >> 16) & 0xFF) / 255.0f * 5.0f;
                float wx = anchor.X + MathF.Cos(angle) * radius + jitter;
                float wz = anchor.Z + MathF.Sin(angle) * radius - jitter;
                float wy = ResolveGroundedSurfaceY(wx, wz, anchor.Y);
                _myceliumTelegraphEngine.RegisterNode(new SVector3(wx, wy, wz), sporeChamberLoaded: (i & 1) == 0);
            }

            _myceliumSnapshotBufIdx = 0;
            CopyMyceliumEngineToFrame(_myceliumTelegraphEngine, _myceliumSnapshotBuffers[0]);
            _myceliumSnapshotBuffer ??= new DoubleBufferedSnapshot<MyceliumTelegraphSnapshotFrame>(_myceliumSnapshotBuffers[0]);
            _myceliumSnapshotBuffer.Publish(_myceliumSnapshotBuffers[0]);
            _myceliumTelegraphInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId) EnsureMyceliumVisuals();
        else if (IsInsideTree()) Callable.From(EnsureMyceliumVisuals).CallDeferred();
    }

    /// <summary>Advances the mycelium telegraph by one 60 Hz tick and publishes a 0B-GC snapshot.</summary>
    public void StepMyceliumTelegraph(ulong microTick)
    {
        SVector3 heroPos = ResolveHeroOrShelterAnchor();
        lock (_myceliumTelegraphLock)
        {
            if (!_myceliumTelegraphInitialized || _myceliumTelegraphEngine == null || _myceliumSnapshotBuffer == null)
                InitMyceliumTelegraph();

            FungalMyceliumTelegraphEngine engine = _myceliumTelegraphEngine!;
            while (_pendingMyceliumRequests.TryDequeue(out MyceliumCommandRequest req))
            {
                switch (req.Kind)
                {
                    case MyceliumCommandKind.Plant:
                    {
                        float wy = ResolveGroundedSurfaceY(req.Position.X, req.Position.Z, req.Position.Y);
                        engine.RegisterNode(new SVector3(req.Position.X, wy, req.Position.Z), req.SporeChamber);
                        break;
                    }
                    case MyceliumCommandKind.Pulse:
                    {
                        uint nearestId = FindNearestNodeId(engine.Nodes, heroPos);
                        if (nearestId != 0) engine.TriggerBioImpulse(nearestId, req.AmplitudeMv, req.PayloadCode, microTick);
                        break;
                    }
                    case MyceliumCommandKind.Clear:
                        engine.Clear();
                        break;
                }
            }

            engine.Tick(microTick, _voxelWorld, fluxBus: _causalFluxBus);
            _myceliumSnapshotBufIdx ^= 1;
            MyceliumTelegraphSnapshotFrame nextFrame = _myceliumSnapshotBuffers[_myceliumSnapshotBufIdx];
            CopyMyceliumEngineToFrame(engine, nextFrame);
            _myceliumSnapshotBuffer!.Publish(nextFrame);
        }
    }

    /// <summary>Main-thread render hook: CW ArrayMesh caps, ImmediateMesh pulse filaments, and Label3D telemetry.</summary>
    public void RenderMyceliumTelegraph()
    {
        MyceliumTelegraphSnapshotFrame? snap = _myceliumSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized) return;
        EnsureMyceliumVisuals();
        if (_myceliumRoot == null) return;

        bool visible = !_isPaused && snap.NodeCount > 0;
        _myceliumRoot.Visible = visible;
        if (!visible) return;

        int nodeCount = Math.Min(snap.NodeCount, MaxMyceliumNodeVisuals);
        for (int i = 0; i < nodeCount; i++)
        {
            ref readonly MyceliumRelayNode node = ref snap.Nodes[i];
            MeshInstance3D? vis = _myceliumNodeVisuals[i];
            if (vis == null) continue;

            float depol01 = Math.Clamp(
                (node.MembranePotentialMv - FungalMyceliumTelegraphEngine.RestingMembranePotentialMv) /
                (FungalMyceliumTelegraphEngine.MaxDepolarizationMv - FungalMyceliumTelegraphEngine.RestingMembranePotentialMv),
                0.0f, 1.0f);
            float scalePulse = 1.0f + depol01 * 0.42f + (node.SporeChamberLoaded != 0 ? 0.14f : 0.0f);

            vis.Visible = true;
            vis.Position = new Vector3(node.Position.X, node.Position.Y + 0.02f, node.Position.Z);
            vis.Scale = new Vector3(scalePulse, 0.90f + depol01 * 0.55f, scalePulse);
            vis.MaterialOverride = depol01 >= 0.35f
                ? _myceliumMatFiring
                : (node.Moisture01 >= 0.55f ? _myceliumMatMoist : _myceliumMatResting);
        }
        for (int i = nodeCount; i < MaxMyceliumNodeVisuals; i++)
            if (_myceliumNodeVisuals[i] != null) _myceliumNodeVisuals[i]!.Visible = false;

        RenderHyphaImmediateFilaments(snap);
        RenderMyceliumTelemetryLabels(snap, nodeCount);
    }

    /// <summary>Handles <c>/mycelium [status|plant|pulse|clear]</c> Command Chat directives.</summary>
    public bool HandleMyceliumTelegraphCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        string verb = parts[0].ToLowerInvariant();
        if (verb != "/mycelium" && verb != "mycelium") return false;

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "plant":
            {
                bool spore = parts.Length >= 3 && parts[2].Equals("spore", StringComparison.OrdinalIgnoreCase);
                SVector3 heroPos = ResolveHeroOrShelterAnchor();
                _pendingMyceliumRequests.Enqueue(new MyceliumCommandRequest(MyceliumCommandKind.Plant, Position: heroPos, SporeChamber: spore));
                _commandChat?.AddLogMessage($"[color=#69f0ae]🍄 Mycelium Telegraph:[/color] Queued relay plant at ({heroPos.X:F1}, {heroPos.Y:F1}, {heroPos.Z:F1}){(spore ? " [Spore Chamber]" : "")}.");
                TriggerAlertBanner("🍄 Fungal Relay Planted", 2.0f, new Color(0.35f, 0.95f, 0.65f));
                return true;
            }
            case "pulse":
            {
                float mv = 55.0f;
                ushort payload = 101;
                if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedMv) && float.IsFinite(parsedMv))
                    mv = Math.Clamp(parsedMv, 5.0f, 120.0f);
                if (parts.Length >= 4 && ushort.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort parsedPayload))
                    payload = parsedPayload;
                _pendingMyceliumRequests.Enqueue(new MyceliumCommandRequest(MyceliumCommandKind.Pulse, AmplitudeMv: mv, PayloadCode: payload));
                _commandChat?.AddLogMessage($"[color=#40e0d0]⚡ Mycelium Telegraph:[/color] Bio-electric impulse queued (+{mv:F1} mV, payload #{payload}).");
                TriggerAlertBanner($"⚡ Mycelium Bio-Impulse (+{mv:F0} mV)", 2.0f, new Color(0.25f, 0.95f, 0.85f));
                return true;
            }
            case "clear":
            case "reset":
                _pendingMyceliumRequests.Enqueue(new MyceliumCommandRequest(MyceliumCommandKind.Clear));
                _lastMyceliumLabelBucket = ulong.MaxValue;
                _lastMyceliumLabelNodeCount = -1;
                _lastMyceliumLabelWaveCount = -1;
                _commandChat?.AddLogMessage("[color=#90caf9]↺ Mycelium Telegraph:[/color] Cleared mycelial nodes and impulse waves.");
                return true;

            case "status":
            default:
            {
                MyceliumTelegraphSnapshotFrame snap = LatestMyceliumTelegraphSnapshot;
                if (!snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]🍄 Mycelium Telegraph:[/color] Not yet initialized.");
                    return true;
                }
                CoreMyceliumSnapshot s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#69f0ae]🍄 Fungal Mycelium Telegraph:[/color] Nodes={0}/{1} | Waves={2}/{3} | MeanMoisture={4:P0} | Peak={5:F1} mV | Fired={6} | Delivered={7} | LastPayload=#{8}",
                    s.ActiveNodeCount, FungalMyceliumTelegraphEngine.MaxNodes, s.ActiveWaveCount, FungalMyceliumTelegraphEngine.MaxWaves,
                    s.MeanMoisture01, s.PeakMembranePotentialMv, s.TotalImpulsesFired, s.TotalImpulsesDelivered, s.LastPayloadCode));
                return true;
            }
        }
    }

    private SVector3 ResolveHeroOrShelterAnchor()
    {
        SVector3 pos;
        lock (_heroInputLock) { pos = _heroKinematicBody.Position; }
        if (pos.LengthSquared() < 1e-4f) pos = new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z);
        return pos;
    }

    private float ResolveGroundedSurfaceY(float worldX, float worldZ, float fallbackY) =>
        _stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(worldX), (int)MathF.Floor(worldZ)) + 1.0f : fallbackY;

    private static uint FindNearestNodeId(ReadOnlySpan<MyceliumRelayNode> nodes, SVector3 targetPos)
    {
        uint bestId = 0;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0) continue;
            float dSq = SVector3.DistanceSquared(nodes[i].Position, targetPos);
            if (dSq < bestDistSq) { bestDistSq = dSq; bestId = nodes[i].NodeId; }
        }
        return bestId;
    }

    private static void CopyMyceliumEngineToFrame(FungalMyceliumTelegraphEngine engine, MyceliumTelegraphSnapshotFrame frame)
    {
        frame.Summary = engine.GetSnapshot();
        frame.NodeCount = engine.CopyNodesTo(frame.Nodes);
        frame.WaveCount = engine.CopyWavesTo(frame.Waves);
        frame.HyphaRangeMeters = engine.HyphaRangeMeters;
        frame.Initialized = true;
    }

    private void RenderHyphaImmediateFilaments(MyceliumTelegraphSnapshotFrame snap)
    {
        if (_myceliumHyphaImmediateMesh == null || _myceliumHyphaMeshInstance == null) return;
        _myceliumHyphaImmediateMesh.ClearSurfaces();
        int nodeCount = snap.NodeCount;
        float rangeSq = snap.HyphaRangeMeters * snap.HyphaRangeMeters;
        bool surfaceOpen = false;

        for (int i = 0; i < nodeCount; i++)
        {
            ref readonly MyceliumRelayNode a = ref snap.Nodes[i];
            for (int j = i + 1; j < nodeCount; j++)
            {
                ref readonly MyceliumRelayNode b = ref snap.Nodes[j];
                if (SVector3.DistanceSquared(a.Position, b.Position) > rangeSq) continue;
                if (!surfaceOpen) { _myceliumHyphaImmediateMesh.SurfaceBegin(Mesh.PrimitiveType.Lines, _myceliumLineMaterial); surfaceOpen = true; }
                float m = 0.5f * (a.Moisture01 + b.Moisture01);
                _myceliumHyphaImmediateMesh.SurfaceSetColor(new Color(0.10f + 0.12f * m, 0.35f + 0.45f * m, 0.32f + 0.40f * m, 1.0f));
                _myceliumHyphaImmediateMesh.SurfaceAddVertex(new Vector3(a.Position.X, a.Position.Y + 0.12f, a.Position.Z));
                _myceliumHyphaImmediateMesh.SurfaceAddVertex(new Vector3(b.Position.X, b.Position.Y + 0.12f, b.Position.Z));
            }
        }

        for (int w = 0; w < snap.WaveCount; w++)
        {
            ref readonly MyceliumImpulseWave wave = ref snap.Waves[w];
            if (wave.Active == 0) continue;
            if (!TryFindSnapshotNodePos(snap, wave.SourceNodeId, out SVector3 srcPos) ||
                !TryFindSnapshotNodePos(snap, wave.TargetNodeId, out SVector3 dstPos)) continue;
            if (!surfaceOpen) { _myceliumHyphaImmediateMesh.SurfaceBegin(Mesh.PrimitiveType.Lines, _myceliumLineMaterial); surfaceOpen = true; }

            SVector3 tail = SVector3.Lerp(srcPos, dstPos, Math.Clamp(wave.Progress01 - 0.18f, 0.0f, 1.0f));
            SVector3 head = SVector3.Lerp(srcPos, dstPos, Math.Clamp(wave.Progress01, 0.0f, 1.0f));
            _myceliumHyphaImmediateMesh.SurfaceSetColor(wave.AmplitudeMv >= 30.0f
                ? new Color(0.35f, 1.00f, 0.92f, 1.0f)
                : new Color(0.95f, 0.85f, 0.25f, 1.0f));
            _myceliumHyphaImmediateMesh.SurfaceAddVertex(new Vector3(tail.X, tail.Y + 0.22f, tail.Z));
            _myceliumHyphaImmediateMesh.SurfaceAddVertex(new Vector3(head.X, head.Y + 0.26f, head.Z));
        }

        if (surfaceOpen) _myceliumHyphaImmediateMesh.SurfaceEnd();
        _myceliumHyphaMeshInstance.Visible = surfaceOpen;
    }

    private void RenderMyceliumTelemetryLabels(MyceliumTelegraphSnapshotFrame snap, int nodeCount)
    {
        ulong bucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshText = _lastMyceliumLabelBucket != bucket ||
                           _lastMyceliumLabelNodeCount != snap.Summary.ActiveNodeCount ||
                           _lastMyceliumLabelWaveCount != snap.Summary.ActiveWaveCount;
        if (refreshText)
        {
            _lastMyceliumLabelBucket = bucket;
            _lastMyceliumLabelNodeCount = snap.Summary.ActiveNodeCount;
            _lastMyceliumLabelWaveCount = snap.Summary.ActiveWaveCount;
        }

        int labeled = Math.Min(nodeCount, MaxMyceliumNodeLabels);
        for (int i = 0; i < labeled; i++)
        {
            Label3D? lbl = _myceliumNodeLabels[i];
            if (lbl == null) continue;
            ref readonly MyceliumRelayNode n = ref snap.Nodes[i];
            lbl.Visible = true;
            lbl.Position = new Vector3(n.Position.X, n.Position.Y + 0.95f, n.Position.Z);
            if (refreshText) lbl.Text = $"#{n.NodeId} {n.MembranePotentialMv:F0}mV | H2O {n.Moisture01:P0}";
        }
        for (int i = labeled; i < MaxMyceliumNodeLabels; i++)
            if (_myceliumNodeLabels[i] != null) _myceliumNodeLabels[i]!.Visible = false;

        if (_myceliumSummaryLabel != null)
        {
            ref readonly MyceliumRelayNode anchorNode = ref snap.Nodes[0];
            _myceliumSummaryLabel.Visible = true;
            _myceliumSummaryLabel.Position = new Vector3(anchorNode.Position.X, anchorNode.Position.Y + 1.55f, anchorNode.Position.Z);
            if (refreshText)
                _myceliumSummaryLabel.Text =
                    $"MYCELIUM | Nodes={snap.Summary.ActiveNodeCount} Waves={snap.Summary.ActiveWaveCount} | " +
                    $"Peak={snap.Summary.PeakMembranePotentialMv:F0}mV | MeanH2O={snap.Summary.MeanMoisture01:P0}";
        }
    }

    private static bool TryFindSnapshotNodePos(MyceliumTelegraphSnapshotFrame snap, uint nodeId, out SVector3 pos)
    {
        for (int i = 0; i < snap.NodeCount; i++)
            if (snap.Nodes[i].NodeId == nodeId) { pos = snap.Nodes[i].Position; return true; }
        pos = default;
        return false;
    }

    private void EnsureMyceliumVisuals()
    {
        if (_myceliumRoot != null || !IsInsideTree()) return;
        _myceliumRoot = new Node3D { Name = "FungalMyceliumTelegraph", Visible = false };
        AddChild(_myceliumRoot);

        _myceliumMatResting = CreateMyceliumMaterial(new Color(0.16f, 0.58f, 0.52f), new Color(0.08f, 0.34f, 0.30f), 0.75f);
        _myceliumMatMoist = CreateMyceliumMaterial(new Color(0.22f, 0.85f, 0.72f), new Color(0.14f, 0.65f, 0.55f), 1.35f);
        _myceliumMatFiring = CreateMyceliumMaterial(new Color(0.45f, 1.00f, 0.90f), new Color(0.32f, 0.95f, 0.82f), 2.40f);
        _myceliumLineMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _myceliumCapMesh = BuildProceduralFungalRelayCapMesh(capRadius: 0.32f, stemRadius: 0.10f, height: 0.48f);

        for (int i = 0; i < MaxMyceliumNodeVisuals; i++)
        {
            var inst = new MeshInstance3D { Name = $"MyceliumRelayCap_{i}", Mesh = _myceliumCapMesh, MaterialOverride = _myceliumMatResting, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
            _myceliumRoot.AddChild(inst);
            _myceliumNodeVisuals[i] = inst;
        }

        _myceliumHyphaImmediateMesh = new ImmediateMesh();
        _myceliumHyphaMeshInstance = new MeshInstance3D { Name = "MyceliumPulseFilaments", Mesh = _myceliumHyphaImmediateMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        _myceliumRoot.AddChild(_myceliumHyphaMeshInstance);

        for (int i = 0; i < MaxMyceliumNodeLabels; i++)
        {
            var lbl = new Label3D { Name = $"MyceliumNodeLabel_{i}", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 26, PixelSize = 0.0065f, OutlineSize = 6, NoDepthTest = true, Modulate = new Color(0.55f, 0.98f, 0.85f), Visible = false };
            _myceliumRoot.AddChild(lbl);
            _myceliumNodeLabels[i] = lbl;
        }

        _myceliumSummaryLabel = new Label3D { Name = "MyceliumSummaryLabel", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 30, PixelSize = 0.007f, OutlineSize = 8, NoDepthTest = true, Modulate = new Color(0.35f, 1.00f, 0.90f), Visible = false };
        _myceliumRoot.AddChild(_myceliumSummaryLabel);
    }

    private static StandardMaterial3D CreateMyceliumMaterial(Color albedo, Color emission, float energy) => new()
    {
        AlbedoColor = albedo, EmissionEnabled = true, Emission = emission, EmissionEnergyMultiplier = energy,
        VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Back, DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
    };

    private static ArrayMesh BuildProceduralFungalRelayCapMesh(float capRadius, float stemRadius, float height)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int sides = 6;
        float stemTopY = height * 0.62f;
        Color stemCol = new(0.62f, 0.78f, 0.72f), capEdgeCol = new(0.38f, 0.92f, 0.82f), capApexCol = new(0.85f, 1.00f, 0.96f);
        Vector3 capApex = new(0.0f, height, 0.0f), stemBaseCenter = Vector3.Zero;

        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * MathF.PI * 2.0f, a1 = ((i + 1) / (float)sides) * MathF.PI * 2.0f;
            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0), c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
            Vector3 sb0 = new(c0 * stemRadius, 0.0f, s0 * stemRadius), sb1 = new(c1 * stemRadius, 0.0f, s1 * stemRadius);
            Vector3 st0 = new(c0 * stemRadius * 0.85f, stemTopY, s0 * stemRadius * 0.85f), st1 = new(c1 * stemRadius * 0.85f, stemTopY, s1 * stemRadius * 0.85f);
            Vector3 ce0 = new(c0 * capRadius, stemTopY, s0 * capRadius), ce1 = new(c1 * capRadius, stemTopY, s1 * capRadius);
            Vector3 stemNormal = new Vector3(c0 + c1, 0.0f, s0 + s1).Normalized(), capNormal = new Vector3(c0 + c1, 0.85f, s0 + s1).Normalized();

            EmitMyceliumTriCw(st, sb0, st0, st1, stemNormal, stemCol);
            EmitMyceliumTriCw(st, sb0, st1, sb1, stemNormal, stemCol);
            EmitMyceliumTriCw(st, stemBaseCenter, sb1, sb0, Vector3.Down, stemCol);
            EmitMyceliumTriCw(st, capApex, ce0, ce1, capNormal, capApexCol);
            EmitMyceliumTriCw(st, st0, ce1, ce0, Vector3.Down, capEdgeCol);
            EmitMyceliumTriCw(st, st0, st1, ce1, Vector3.Down, capEdgeCol);
        }
        return st.Commit();
    }

    private static void EmitMyceliumTriCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 outwardNormal, Color col)
    {
        if ((b - a).Cross(c - a).Dot(outwardNormal) > 0.0f) (b, c) = (c, b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(c);
    }
}
