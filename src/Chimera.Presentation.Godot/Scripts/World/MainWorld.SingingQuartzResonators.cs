using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using CorePiezoSnapshotFrame = Chimera.Core.Physics.SingingQuartzResonatorSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="SingingQuartzResonatorEngine"/>.
/// Couples hexagonal piezoelectric crystal resonator spires to <see cref="VoxelWorld"/> quartz/crystal
/// strata and <see cref="EarthPulseLoomEngine"/> crustal waves, publishes lock-free
/// <see cref="Chimera.Core.Presentation.DoubleBufferedSnapshot{T}"/> telemetry, renders procedural
/// CW-wound <see cref="ArrayMesh"/> hexagonal crystal spire clusters (<see cref="BaseMaterial3D.CullModeEnum.Back"/>,
/// zero BoxMesh/SphereMesh/CylinderMesh) with <see cref="Label3D"/> voltage/strain/Q/seismic telemetry,
/// and handles <c>/quartz [status|place|ping|tune|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum PiezoCommandKind : byte
    {
        Place = 0,
        Ping = 1,
        Tune = 2,
        Reset = 3
    }

    private readonly record struct PiezoCommandRequest(
        PiezoCommandKind Kind,
        uint ResonatorId,
        SVector3 Position,
        float FloatValue,
        bool HasExplicitPosition);

    private readonly object _singingQuartzResonatorLock = new();
    private SingingQuartzResonatorEngine? _singingQuartzResonatorEngine;
    private readonly SingingQuartzResonatorSnapshotBuffer _piezoFallbackSnapshot = new();
    private readonly ConcurrentQueue<PiezoCommandRequest> _pendingPiezoRequests = new();
    private bool _singingQuartzResonatorsInitialized;

    private Node3D? _singingQuartzResonatorsRoot;
    private ArrayMesh? _piezoCrystalSpireMesh;
    private readonly Node3D?[] _piezoNodeRoots = new Node3D?[SingingQuartzResonatorEngine.MaxResonators];
    private readonly MeshInstance3D?[] _piezoCrystalMeshes = new MeshInstance3D?[SingingQuartzResonatorEngine.MaxResonators];
    private readonly StandardMaterial3D?[] _piezoSlotMaterials = new StandardMaterial3D?[SingingQuartzResonatorEngine.MaxResonators];
    private readonly Label3D?[] _piezoTelemetryLabels = new Label3D?[SingingQuartzResonatorEngine.MaxResonators];
    private ulong _lastPiezoLabelRefreshTick = ulong.MaxValue;

    /// <summary>Latest lock-free double-buffered snapshot of the piezoelectric crystal resonator network.</summary>
    public SingingQuartzResonatorSnapshotBuffer LatestSingingQuartzResonatorSnapshot =>
        _singingQuartzResonatorEngine?.SnapshotBuffer.Current ?? _piezoFallbackSnapshot;

    /// <summary>
    /// Initializes <see cref="SingingQuartzResonatorEngine"/> on procedural terrain near the shelter
    /// and publishes baseline telemetry. Hook for <c>MainWorld.Startup.cs</c>.
    /// </summary>
    public void InitSingingQuartzResonators()
    {
        SVector3 anchor = ResolveProceduralPiezoAnchor(_shelterCenterPos.X + 8.0f, _shelterCenterPos.Z + 8.0f);

        lock (_singingQuartzResonatorLock)
        {
            _singingQuartzResonatorEngine ??= new SingingQuartzResonatorEngine();
            _singingQuartzResonatorEngine.Reset();
            _singingQuartzResonatorEngine.AttachFluxBus(_causalFluxBus);
            _singingQuartzResonatorEngine.RegisterResonator(anchor, SingingQuartzResonatorEngine.DefaultNaturalFrequencyHz);
            _singingQuartzResonatorEngine.Step(0UL, _voxelWorld, _tectonicSeismicEngine, fluxBus: _causalFluxBus);
            _singingQuartzResonatorsInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureSingingQuartzResonatorVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureSingingQuartzResonatorVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// Thread-safely queues a localized mechanical stress ping (Pa) at <paramref name="worldPos"/>
    /// to excite nearby crystal resonators on the next 60 Hz simulation step.
    /// </summary>
    public void EnqueuePiezoPingAtPosition(SVector3 worldPos, float stressImpulsePa, float radiusMeters = 12.0f)
    {
        if (!float.IsFinite(stressImpulsePa) || stressImpulsePa <= 0.0f) return;
        _pendingPiezoRequests.Enqueue(new PiezoCommandRequest(
            PiezoCommandKind.Ping,
            0u,
            worldPos,
            Math.Clamp(stressImpulsePa, 100.0f, 1.0e7f),
            HasExplicitPosition: true));
    }

    /// <summary>
    /// 60 Hz simulation worker hook: drains queued commands, steps resonators against
    /// <see cref="VoxelWorld"/> and <see cref="EarthPulseLoomEngine"/>, and publishes
    /// the lock-free <see cref="Chimera.Core.Presentation.DoubleBufferedSnapshot{T}"/>.
    /// Hook for <c>MainWorld.SimulationWorker.cs</c>.
    /// </summary>
    public void StepSingingQuartzResonators(ulong microTick)
    {
        lock (_singingQuartzResonatorLock)
        {
            if (!_singingQuartzResonatorsInitialized || _singingQuartzResonatorEngine == null)
            {
                InitSingingQuartzResonators();
            }

            SingingQuartzResonatorEngine engine = _singingQuartzResonatorEngine!;
            DrainPiezoCommandRequestsLocked(engine);
            engine.Step(microTick, _voxelWorld, _tectonicSeismicEngine, fluxBus: _causalFluxBus);
        }
    }

    /// <summary>
    /// Main-thread render hook: reads <see cref="LatestSingingQuartzResonatorSnapshot"/> lock-free,
    /// animates procedural CW hexagonal crystal spires, modulates resonant emission, and updates
    /// <see cref="Label3D"/> voltage/strain/Q/seismic telemetry. Hook for <c>MainWorld.Process.cs</c>.
    /// </summary>
    public void RenderSingingQuartzResonators()
    {
        SingingQuartzResonatorSnapshotBuffer snap = LatestSingingQuartzResonatorSnapshot;
        if (!snap.Initialized) return;

        EnsureSingingQuartzResonatorVisuals();
        if (_singingQuartzResonatorsRoot == null) return;

        bool anyVisible = snap.NodeCount > 0 && !_isPaused;
        _singingQuartzResonatorsRoot.Visible = anyVisible;
        if (!anyVisible) return;

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastPiezoLabelRefreshTick != labelBucket;
        if (refreshLabels) _lastPiezoLabelRefreshTick = labelBucket;

        int count = Math.Min(snap.NodeCount, SingingQuartzResonatorEngine.MaxResonators);
        for (int i = 0; i < count; i++)
        {
            ref readonly SingingQuartzResonatorNode node = ref snap.Nodes[i];
            Node3D? root = _piezoNodeRoots[i];
            MeshInstance3D? mesh = _piezoCrystalMeshes[i];
            StandardMaterial3D? mat = _piezoSlotMaterials[i];
            Label3D? label = _piezoTelemetryLabels[i];
            if (root == null || mesh == null || mat == null || label == null) continue;

            if (!node.IsActive)
            {
                root.Visible = false;
                continue;
            }

            root.Visible = true;
            root.Position = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            // Subtle lattice resonance vibration + axial strain breathing
            float voltageNorm = Math.Clamp(node.OutputVoltageV / 250.0f, 0.0f, 1.0f);
            float dispScale = Math.Clamp(node.LatticeDisplacementM * 4.5f, -0.14f, 0.14f);
            float radialScale = 1.0f - (dispScale * 0.35f);
            float verticalScale = 1.0f + dispScale;
            float microJitter = voltageNorm * 0.014f * MathF.Sin((snap.Summary.MicroTickIndex + (ulong)i * 5UL) * 0.95f);

            mesh.Position = new GVector3(microJitter, 0.0f, -microJitter * 0.7f);
            mesh.Scale = new GVector3(radialScale, verticalScale, radialScale);

            // Shift crystal emission from deep quartz-amethyst at rest to bright cyan-electric on voltage/resonance
            float glowMix = Math.Clamp(MathF.Max(voltageNorm, node.ResonanceMatch01 * 0.75f), 0.0f, 1.0f);
            mat.Emission = new GColor(
                0.38f - (0.20f * glowMix),
                0.24f + (0.68f * glowMix),
                0.78f + (0.22f * glowMix));
            mat.EmissionEnergyMultiplier = 0.25f + (2.35f * glowMix);

            if (refreshLabels)
            {
                float microStrain = node.MechanicalStrain * 1.0e6f;
                label.Modulate = node.OutputVoltageV >= 50.0f
                    ? new GColor(0.42f, 0.96f, 1.0f)
                    : new GColor(0.76f, 0.72f, 0.98f);
                label.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "QUARTZ #{0} | Charge {1:F1} ({2:F2})\n" +
                    "Strain {3:F1} | Tone={4:F1} | Pitch={5:F1} Hz\n" +
                    "EarthPulse {6:P0} | Match {7:P0} | Crystals {8}",
                    node.ResonatorId,
                    node.OutputVoltageV,
                    node.StoredEnergyJ,
                    microStrain,
                    node.QualityFactorQ,
                    node.NaturalFrequencyHz,
                    node.SeismicCoupling01,
                    node.ResonanceMatch01,
                    node.NearbyCrystalVoxelCount);
            }
        }

        for (int i = count; i < SingingQuartzResonatorEngine.MaxResonators; i++)
        {
            if (_piezoNodeRoots[i] != null) _piezoNodeRoots[i]!.Visible = false;
        }
    }

    /// <summary>
    /// Builds the single-line <c>F3</c> diagnostics overlay string for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string BuildSingingQuartzResonatorsDebugOverlayLine()
    {
        SingingQuartzResonatorSnapshotBuffer snap = LatestSingingQuartzResonatorSnapshot;
        if (!snap.Initialized)
        {
            return "Singing Quartz Resonators: Offline";
        }

        CorePiezoSnapshotFrame s = snap.Summary;
        return string.Format(
            CultureInfo.InvariantCulture,
            "Singing Quartz Resonators: Active={0} | TotalCharge={1:F1} (Peak {2:F1}) | Stored={3:F2} | MeanTone={4:F1} | Stress={5:F1} kPa | Match={6:P0} [/quartz]",
            s.ActiveResonatorCount,
            s.TotalOutputVoltageV,
            s.PeakOutputVoltageV,
            s.TotalStoredEnergyJ,
            s.MeanQualityFactorQ,
            s.PeakMechanicalStressPa * 0.001f,
            s.MeanResonanceMatch01);
    }

    /// <summary>
    /// Handles <c>/quartz [status|place [x y z] [freqHz]|ping [kPa]|tune &lt;id&gt; &lt;freqHz&gt;|reset]</c>
    /// Command Chat directives. Hook for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleSingingQuartzResonatorsCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        string verb = parts[0].ToLowerInvariant();
        if (verb != "/quartz" && verb != "quartz") return false;

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "place":
            {
                SVector3 targetPos = default;
                bool hasCoords = false;
                float freqHz = SingingQuartzResonatorEngine.DefaultNaturalFrequencyHz;

                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                    if (parts.Length >= 6 &&
                        float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float f5) &&
                        float.IsFinite(f5))
                    {
                        freqHz = Math.Clamp(f5, SingingQuartzResonatorEngine.MinNaturalFrequencyHz, SingingQuartzResonatorEngine.MaxNaturalFrequencyHz);
                    }
                }
                else if (parts.Length >= 3 &&
                         float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float f2) &&
                         float.IsFinite(f2))
                {
                    freqHz = Math.Clamp(f2, SingingQuartzResonatorEngine.MinNaturalFrequencyHz, SingingQuartzResonatorEngine.MaxNaturalFrequencyHz);
                }

                _pendingPiezoRequests.Enqueue(new PiezoCommandRequest(
                    PiezoCommandKind.Place,
                    0u,
                    targetPos,
                    freqHz,
                    hasCoords));
                _commandChat?.AddLogMessage(
                    $"[color=#b39ddb]💎 Singing Quartz Resonator:[/color] Crystal spire placement queued (pitch={freqHz:F1} Hz).");
                TriggerAlertBanner($"💎 Singing Quartz Spire Queued ({freqHz:F1} Hz)", 2.0f, new GColor(0.68f, 0.56f, 0.98f));
                return true;
            }

            case "ping":
            case "strike":
            case "pulse":
            {
                float impulseKpa = parts.Length >= 3 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedKpa) &&
                    float.IsFinite(parsedKpa)
                    ? Math.Clamp(parsedKpa, 1.0f, 10_000.0f)
                    : 180.0f;

                GVector3 heroPos = _cameraController?.HeroPosition ?? _shelterCenterPos;
                _pendingPiezoRequests.Enqueue(new PiezoCommandRequest(
                    PiezoCommandKind.Ping,
                    0u,
                    new SVector3(heroPos.X, heroPos.Y, heroPos.Z),
                    impulseKpa * 1000.0f,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage(
                    $"[color=#80deea]⚡ Singing Quartz Strike:[/color] Injected [b]{impulseKpa:F0} kPa[/b] harmonic impulse into active crystals.");
                TriggerAlertBanner($"⚡ Singing Quartz Strike ({impulseKpa:F0} kPa)", 2.0f, new GColor(0.42f, 0.92f, 1.0f));
                return true;
            }

            case "tune":
            {
                if (parts.Length < 4 ||
                    !uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint targetId) ||
                    !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float freqHz) ||
                    !float.IsFinite(freqHz))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /quartz tune <id> <freqHz>");
                    return true;
                }

                float clamped = Math.Clamp(freqHz, SingingQuartzResonatorEngine.MinNaturalFrequencyHz, SingingQuartzResonatorEngine.MaxNaturalFrequencyHz);
                _pendingPiezoRequests.Enqueue(new PiezoCommandRequest(
                    PiezoCommandKind.Tune,
                    targetId,
                    default,
                    clamped,
                    HasExplicitPosition: false));
                _commandChat?.AddLogMessage(
                    $"[color=#b39ddb]💎 Singing Quartz #{targetId}:[/color] Tuning crystal pitch to {clamped:F1} Hz.");
                return true;
            }

            case "reset":
            case "clear":
                _pendingPiezoRequests.Enqueue(new PiezoCommandRequest(PiezoCommandKind.Reset, 0u, default, 0.0f, false));
                _commandChat?.AddLogMessage("[color=#90caf9]↺ Singing Quartz Resonators:[/color] Resetting crystal song and stored charge.");
                return true;

            case "status":
            default:
            {
                SingingQuartzResonatorSnapshotBuffer snap = LatestSingingQuartzResonatorSnapshot;
                if (!snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]💎 Singing Quartz Resonators:[/color] Not yet initialized.");
                    return true;
                }

                CorePiezoSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#b39ddb]💎 Singing Quartz Resonators ({0} active):[/color] " +
                    "TotalCharge={1:F1} | PeakCharge={2:F1} | Stored={3:F2} | MeanTone={4:F1} | PeakStress={5:F1} kPa | Match={6:P0} | Voxels={7}",
                    s.ActiveResonatorCount,
                    s.TotalOutputVoltageV,
                    s.PeakOutputVoltageV,
                    s.TotalStoredEnergyJ,
                    s.MeanQualityFactorQ,
                    s.PeakMechanicalStressPa * 0.001f,
                    s.MeanResonanceMatch01,
                    s.CoupledVoxelsSampled));

                int limit = Math.Min(snap.NodeCount, 6);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly SingingQuartzResonatorNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • Q#{0} @ ({1:F1},{2:F1},{3:F1}): Charge={4:F1} | Stored={5:F2} ({6:F0}) | Strain={7:F1} | Tone={8:F1} | Bind={9:F2} | EarthPulse={10:P0} | Crystals={11}",
                        n.ResonatorId, n.Position.X, n.Position.Y, n.Position.Z,
                        n.OutputVoltageV, n.StoredEnergyJ, n.StoredChargeUc,
                        n.MechanicalStrain * 1.0e6f, n.QualityFactorQ, n.PiezoCouplingCoeff,
                        n.SeismicCoupling01, n.NearbyCrystalVoxelCount));
                }

                return true;
            }
        }
    }

    private SVector3 ResolveProceduralPiezoAnchor(float targetX, float targetZ)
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

    private void DrainPiezoCommandRequestsLocked(SingingQuartzResonatorEngine engine)
    {
        while (_pendingPiezoRequests.TryDequeue(out PiezoCommandRequest req))
        {
            switch (req.Kind)
            {
                case PiezoCommandKind.Place:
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
                        placePos = ResolveProceduralPiezoAnchor(heroPos.X + 2.5f, heroPos.Z + 1.5f);
                    }

                    uint id = engine.RegisterResonator(placePos, req.FloatValue);
                    if (id > 0u && _voxelWorld != null)
                    {
                        int bx = (int)MathF.Floor(placePos.X);
                        int by = (int)MathF.Floor(placePos.Y);
                        int bz = (int)MathF.Floor(placePos.Z);
                        _voxelWorld.SetVoxel(bx, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.RockQuartzite));
                        RequestRemesh(RemeshWriter.Construction);
                    }
                    break;
                }

                case PiezoCommandKind.Ping:
                    if (req.HasExplicitPosition)
                    {
                        engine.PingAtPosition(req.Position, req.FloatValue, radiusMeters: 16.0f);
                    }
                    else
                    {
                        ReadOnlySpan<SingingQuartzResonatorNode> nodes = engine.Nodes;
                        for (int i = 0; i < nodes.Length; i++)
                        {
                            engine.PingResonator(nodes[i].ResonatorId, req.FloatValue);
                        }
                    }
                    break;

                case PiezoCommandKind.Tune:
                    engine.SetNaturalFrequency(req.ResonatorId, req.FloatValue);
                    break;

                case PiezoCommandKind.Reset:
                    engine.ResetOscillationState();
                    break;
            }
        }
    }

    private void EnsureSingingQuartzResonatorVisuals()
    {
        if (_singingQuartzResonatorsRoot != null && IsInstanceValid(_singingQuartzResonatorsRoot)) return;
        if (!IsInsideTree()) return;

        _singingQuartzResonatorsRoot = new Node3D { Name = "SingingQuartzResonatorsRoot", Visible = false };
        AddChild(_singingQuartzResonatorsRoot);

        _piezoCrystalSpireMesh ??= BuildProceduralQuartzCrystalSpireMesh();

        for (int i = 0; i < SingingQuartzResonatorEngine.MaxResonators; i++)
        {
            var unitRoot = new Node3D { Name = $"SingingQuartzResonator_{i}", Visible = false };
            var slotMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new GColor(0.38f, 0.24f, 0.78f),
                EmissionEnergyMultiplier = 0.25f,
                Metallic = 0.22f,
                Roughness = 0.24f,
                CullMode = BaseMaterial3D.CullModeEnum.Back,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
            };
            var spireMesh = new MeshInstance3D
            {
                Name = $"CrystalSpire_{i}",
                Mesh = _piezoCrystalSpireMesh,
                MaterialOverride = slotMat
            };
            var label = new Label3D
            {
                Name = $"Telemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 2.25f, 0.0f),
                PixelSize = 0.0082f,
                FontSize = 24,
                OutlineSize = 5,
                NoDepthTest = false
            };

            unitRoot.AddChild(spireMesh);
            unitRoot.AddChild(label);
            _singingQuartzResonatorsRoot.AddChild(unitRoot);

            _piezoNodeRoots[i] = unitRoot;
            _piezoCrystalMeshes[i] = spireMesh;
            _piezoSlotMaterials[i] = slotMat;
            _piezoTelemetryLabels[i] = label;
        }
    }

    /// <summary>
    /// Procedurally constructs a faceted hexagonal piezoelectric quartz crystal cluster spire
    /// on a stepped quartzite-copper plinth with strict Godot 4 Clockwise (CW) front-facing winding
    /// and backface culling (<see cref="BaseMaterial3D.CullModeEnum.Back"/>).
    /// Zero BoxMesh/SphereMesh/CylinderMesh mockups.
    /// </summary>
    private static ArrayMesh BuildProceduralQuartzCrystalSpireMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 1. Hexagonal stone & copper grounding plinth
        AddHexPrismCw(st, GVector3.Zero, baseRadius: 0.44f, topRadius: 0.38f, height: 0.16f,
            sideCol: new GColor(0.24f, 0.25f, 0.31f), capCol: new GColor(0.32f, 0.34f, 0.42f));
        AddHexPrismCw(st, new GVector3(0.0f, 0.16f, 0.0f), baseRadius: 0.33f, topRadius: 0.29f, height: 0.08f,
            sideCol: new GColor(0.72f, 0.44f, 0.24f), capCol: new GColor(0.84f, 0.54f, 0.30f));

        // 2. Central hexagonal quartz resonator spire with pyramidal crystal apex
        AddHexCrystalSpireCw(
            st,
            origin: new GVector3(0.0f, 0.24f, 0.0f),
            axisDir: GVector3.Up,
            baseRadius: 0.18f,
            shoulderRadius: 0.16f,
            shaftHeight: 0.92f,
            tipHeight: 0.34f,
            baseCol: new GColor(0.42f, 0.24f, 0.78f),
            midCol: new GColor(0.58f, 0.44f, 0.94f),
            tipCol: new GColor(0.78f, 0.92f, 1.0f));

        // 3. Three canted secondary crystal shards (120-deg harmonic triad)
        for (int s = 0; s < 3; s++)
        {
            float angle = s * (MathF.Tau / 3.0f) + 0.35f;
            float cosA = MathF.Cos(angle);
            float sinA = MathF.Sin(angle);
            GVector3 shardOrigin = new(cosA * 0.18f, 0.20f, sinA * 0.18f);
            GVector3 shardDir = new GVector3(cosA * 0.42f, 0.91f, sinA * 0.42f).Normalized();

            AddHexCrystalSpireCw(
                st,
                origin: shardOrigin,
                axisDir: shardDir,
                baseRadius: 0.10f,
                shoulderRadius: 0.085f,
                shaftHeight: 0.46f + (s * 0.06f),
                tipHeight: 0.20f,
                baseCol: new GColor(0.36f, 0.22f, 0.70f),
                midCol: new GColor(0.52f, 0.56f, 0.96f),
                tipCol: new GColor(0.74f, 0.94f, 1.0f));
        }

        return st.Commit();
    }

    private static void AddHexPrismCw(
        SurfaceTool st,
        GVector3 origin,
        float baseRadius,
        float topRadius,
        float height,
        GColor sideCol,
        GColor capCol)
    {
        const int sides = 6;
        GVector3 topCenter = origin + new GVector3(0.0f, height, 0.0f);
        GVector3 botCenter = origin;

        for (int i = 0; i < sides; i++)
        {
            float a0 = i * (MathF.Tau / sides);
            float a1 = (i + 1) * (MathF.Tau / sides);

            GVector3 b0 = origin + new GVector3(MathF.Cos(a0) * baseRadius, 0.0f, MathF.Sin(a0) * baseRadius);
            GVector3 b1 = origin + new GVector3(MathF.Cos(a1) * baseRadius, 0.0f, MathF.Sin(a1) * baseRadius);
            GVector3 t0 = origin + new GVector3(MathF.Cos(a0) * topRadius, height, MathF.Sin(a0) * topRadius);
            GVector3 t1 = origin + new GVector3(MathF.Cos(a1) * topRadius, height, MathF.Sin(a1) * topRadius);

            float midA = (a0 + a1) * 0.5f;
            GVector3 sideNormal = new GVector3(MathF.Cos(midA), 0.12f, MathF.Sin(midA)).Normalized();
            float shade = 0.85f + 0.15f * MathF.Sin(midA + 0.6f);
            GColor shadedSide = new(sideCol.R * shade, sideCol.G * shade, sideCol.B * shade, 1.0f);

            EmitPiezoTriCw(st, b0, t0, t1, sideNormal, shadedSide);
            EmitPiezoTriCw(st, b0, t1, b1, sideNormal, shadedSide);
            EmitPiezoTriCw(st, topCenter, t0, t1, GVector3.Up, capCol);
            EmitPiezoTriCw(st, botCenter, b1, b0, GVector3.Down, capCol * 0.65f);
        }
    }

    private static void AddHexCrystalSpireCw(
        SurfaceTool st,
        GVector3 origin,
        GVector3 axisDir,
        float baseRadius,
        float shoulderRadius,
        float shaftHeight,
        float tipHeight,
        GColor baseCol,
        GColor midCol,
        GColor tipCol)
    {
        const int sides = 6;
        GVector3 up = axisDir.Normalized();
        GVector3 refVec = MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Forward;
        GVector3 tangent = up.Cross(refVec).Normalized();
        GVector3 bitangent = up.Cross(tangent).Normalized();

        GVector3 shoulderCenter = origin + (up * shaftHeight);
        GVector3 apex = origin + (up * (shaftHeight + tipHeight));

        for (int i = 0; i < sides; i++)
        {
            float a0 = i * (MathF.Tau / sides);
            float a1 = (i + 1) * (MathF.Tau / sides);
            float midA = (a0 + a1) * 0.5f;

            GVector3 dir0 = (tangent * MathF.Cos(a0)) + (bitangent * MathF.Sin(a0));
            GVector3 dir1 = (tangent * MathF.Cos(a1)) + (bitangent * MathF.Sin(a1));
            GVector3 radialOut = ((tangent * MathF.Cos(midA)) + (bitangent * MathF.Sin(midA))).Normalized();

            GVector3 b0 = origin + (dir0 * baseRadius);
            GVector3 b1 = origin + (dir1 * baseRadius);
            GVector3 s0 = shoulderCenter + (dir0 * shoulderRadius);
            GVector3 s1 = shoulderCenter + (dir1 * shoulderRadius);

            float facetShade = 0.84f + 0.16f * MathF.Cos(midA - 0.7f);
            GColor shaftColor = new(
                ((baseCol.R + midCol.R) * 0.5f) * facetShade,
                ((baseCol.G + midCol.G) * 0.5f) * facetShade,
                ((baseCol.B + midCol.B) * 0.5f) * facetShade,
                1.0f);
            GColor apexColor = new(
                Mathf.Clamp(tipCol.R * (0.90f + 0.10f * facetShade), 0.0f, 1.0f),
                Mathf.Clamp(tipCol.G * (0.90f + 0.10f * facetShade), 0.0f, 1.0f),
                Mathf.Clamp(tipCol.B * (0.90f + 0.10f * facetShade), 0.0f, 1.0f),
                1.0f);

            // Crystal shaft quad (2 CW triangles)
            EmitPiezoTriCw(st, b0, s0, s1, radialOut, shaftColor);
            EmitPiezoTriCw(st, b0, s1, b1, radialOut, shaftColor);

            // Crystal pyramidal apex facet (CW triangle)
            GVector3 tipNormal = (radialOut + (up * 0.65f)).Normalized();
            EmitPiezoTriCw(st, s0, apex, s1, tipNormal, apexColor);

            // Crystal base cap
            EmitPiezoTriCw(st, origin, b1, b0, -up, baseCol * 0.65f);
        }
    }

    private static void EmitPiezoTriCw(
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
