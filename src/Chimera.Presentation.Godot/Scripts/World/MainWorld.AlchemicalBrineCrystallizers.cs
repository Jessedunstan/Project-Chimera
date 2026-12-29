using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CorePrecipSnapshotFrame = Chimera.Core.Physics.AlchemicalBrineCrystallizerSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="AlchemicalBrineCrystallizerEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted
/// micro-voxel mineral basins via <see cref="VoxelToolMeshBuilder"/> alongside CW-wound
/// procedural <see cref="ArrayMesh"/> hydrothermal sinter cones and crystal baffles
/// (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-unit <see cref="Label3D"/> Arrhenius supersaturation/pH/ore/scale telemetry,
/// exposes F3 debug overlay helper, and handles <c>/crystallize [status|place|descale|ph|harvest|inspect]</c>.
/// </summary>
public partial class MainWorld
{
    private enum PrecipitatorCommandKind : byte
    {
        Place = 0,
        Descale = 1,
        SetPh = 2,
        Harvest = 3
    }

    private readonly record struct PrecipitatorCommandRequest(
        PrecipitatorCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatValue,
        bool HasExplicitPosition,
        bool HasExplicitValue);

    private readonly object _precipitatorLock = new();
    private AlchemicalBrineCrystallizerEngine? _precipitatorEngine;
    private DoubleBufferedSnapshot<AlchemicalBrineCrystallizerSnapshotBuffer>? _precipitatorSnapshotBuffer;
    private readonly ConcurrentQueue<PrecipitatorCommandRequest> _pendingPrecipitatorRequests = new();
    private bool _precipitatorInitialized;

    private Node3D? _precipRoot;
    private ArrayMesh? _precipBasinMesh;
    private ArrayMesh? _precipSinterConeMesh;
    private ArrayMesh? _precipCrystalBafflesMesh;

    private StandardMaterial3D? _precipMatBasinIdle;
    private StandardMaterial3D? _precipMatBasinActive;
    private StandardMaterial3D? _precipMatBasinFouled;
    private StandardMaterial3D? _precipMatSinterTravertine;
    private StandardMaterial3D? _precipMatSinterFouled;
    private StandardMaterial3D? _precipMatCrystalIdle;
    private StandardMaterial3D? _precipMatCrystalNucleating;
    private StandardMaterial3D? _precipMatCrystalPrecipitating;
    private StandardMaterial3D? _precipMatCrystalFouled;
    private StandardMaterial3D? _precipMatCrystalDescaled;

    private readonly Node3D?[] _precipUnitRoots = new Node3D?[AlchemicalBrineCrystallizerEngine.MaxNodes];
    private readonly MeshInstance3D?[] _precipBasinMeshes = new MeshInstance3D?[AlchemicalBrineCrystallizerEngine.MaxNodes];
    private readonly MeshInstance3D?[] _precipConeMeshes = new MeshInstance3D?[AlchemicalBrineCrystallizerEngine.MaxNodes];
    private readonly MeshInstance3D?[] _precipBaffleMeshes = new MeshInstance3D?[AlchemicalBrineCrystallizerEngine.MaxNodes];
    private readonly Label3D?[] _precipUnitLabels = new Label3D?[AlchemicalBrineCrystallizerEngine.MaxNodes];
    private readonly AlchemicalBrineCrystallizerStatus[] _lastRenderedPrecipStatus =
        new AlchemicalBrineCrystallizerStatus[AlchemicalBrineCrystallizerEngine.MaxNodes];
    private ulong _lastPrecipLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for geochemical mineral precipitators.</summary>
    public DoubleBufferedSnapshot<AlchemicalBrineCrystallizerSnapshotBuffer>? AlchemicalBrineCrystallizerSnapshotBuffer =>
        _precipitatorSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of the geochemical mineral precipitator network.</summary>
    public AlchemicalBrineCrystallizerSnapshotBuffer? LatestAlchemicalBrineCrystallizerSnapshot =>
        _precipitatorSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook for <c>MainWorld.Startup.cs</c>: initializes baseline geochemical mineral precipitators
    /// on procedural terrain near the shelter, attaches <c>UnifiedPotentialField</c> and <c>CausalFluxBus</c>,
    /// and publishes the initial snapshot.
    /// </summary>
    public void InitAlchemicalBrineCrystallizers()
    {
        SVector3 anchor = ResolveProceduralPrecipitatorAnchor(_shelterCenterPos.X - 9.0f, _shelterCenterPos.Z + 11.0f);

        lock (_precipitatorLock)
        {
            _precipitatorEngine ??= new AlchemicalBrineCrystallizerEngine();
            _precipitatorEngine.Reset();
            _precipitatorEngine.AttachFluxBus(_causalFluxBus);
            _precipitatorEngine.AttachUnifiedField(_unifiedPotentialField);

            _precipitatorEngine.RegisterPrecipitator(
                anchor,
                AlchemicalBrineCrystallizerEngine.DefaultTargetPh,
                AlchemicalBrineCrystallizerEngine.DefaultInitialSoluteGPerL,
                AlchemicalBrineCrystallizerEngine.DefaultRedoxPotentialMv,
                AlchemicalBrineCrystallizerEngine.DefaultBaffleSurfaceAreaM2);

            _precipitatorEngine.Step(
                0UL,
                _voxelWorld,
                _causalFluxBus,
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ,
                _unifiedPotentialField);

            _precipitatorSnapshotBuffer = _precipitatorEngine.SnapshotBuffer;
            _precipitatorInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsurePrecipitatorVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsurePrecipitatorVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook for <c>MainWorld.SimulationWorker.cs</c>:
    /// drains queued commands, steps <see cref="AlchemicalBrineCrystallizerEngine"/> against
    /// <see cref="VoxelWorld"/>, optional <c>DfPressurizedHydrologyEngine</c>, <c>UnifiedPotentialField</c>,
    /// and <c>CausalFluxBus</c>, and publishes an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepAlchemicalBrineCrystallizers(ulong microTick)
    {
        lock (_precipitatorLock)
        {
            if (!_precipitatorInitialized || _precipitatorEngine == null || _precipitatorSnapshotBuffer == null)
            {
                InitAlchemicalBrineCrystallizers();
            }

            AlchemicalBrineCrystallizerEngine engine = _precipitatorEngine!;
            engine.AttachFluxBus(_causalFluxBus);
            engine.AttachUnifiedField(_unifiedPotentialField);
            DrainPrecipitatorCommandsLocked(engine);
            engine.Step(
                microTick,
                _voxelWorld,
                _causalFluxBus,
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ,
                _unifiedPotentialField);
            _precipitatorSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook for <c>MainWorld.Process.cs</c>: updates sculpted micro-voxel
    /// mineral basins, CW-wound hydrothermal sinter cones, crystal baffles, and per-unit
    /// <see cref="Label3D"/> Arrhenius supersaturation/pH/ore/scale telemetry.
    /// </summary>
    public void RenderAlchemicalBrineCrystallizers()
    {
        AlchemicalBrineCrystallizerSnapshotBuffer? snap = _precipitatorSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsurePrecipitatorVisuals();
        if (_precipRoot == null)
        {
            return;
        }

        bool anyActive = snap.NodeCount > 0 && !_isPaused;
        _precipRoot.Visible = anyActive;
        if (!anyActive)
        {
            return;
        }

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastPrecipLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastPrecipLabelRefreshTick = labelBucket;
        }

        int count = Math.Min(snap.NodeCount, AlchemicalBrineCrystallizerEngine.MaxNodes);
        for (int i = 0; i < count; i++)
        {
            ref readonly AlchemicalBrineCrystallizerNode node = ref snap.Nodes[i];
            Node3D? unitRoot = _precipUnitRoots[i];
            MeshInstance3D? basin = _precipBasinMeshes[i];
            MeshInstance3D? cone = _precipConeMeshes[i];
            MeshInstance3D? baffles = _precipBaffleMeshes[i];
            Label3D? label = _precipUnitLabels[i];

            if (unitRoot == null || basin == null || cone == null || baffles == null || label == null)
            {
                continue;
            }

            if (node.IsActive == 0)
            {
                unitRoot.Visible = false;
                continue;
            }

            unitRoot.Visible = true;
            unitRoot.Position = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            basin.MaterialOverride = node.IsScaleFouled
                ? _precipMatBasinFouled
                : ((node.IsPrecipitating || node.IsNucleating) ? _precipMatBasinActive : _precipMatBasinIdle);

            cone.MaterialOverride = node.IsScaleFouled
                ? _precipMatSinterFouled
                : _precipMatSinterTravertine;

            float coneGrowthScale = Math.Clamp(0.88f + (node.SinterConeMassKg * 0.008f), 0.88f, 1.45f);
            cone.Scale = new GVector3(coneGrowthScale, coneGrowthScale, coneGrowthScale);

            baffles.MaterialOverride = ResolveCrystalBaffleMaterial(node.Status);
            float crystalScale = Math.Clamp(0.90f + (node.RecoveredOreKg * 0.012f), 0.90f, 1.50f);
            baffles.Scale = new GVector3(crystalScale, crystalScale, crystalScale);

            if (node.IsPrecipitating || node.IsNucleating)
            {
                baffles.Rotation = new GVector3(0.0f, (snap.Summary.MicroTickIndex * 0.004f) + (i * 0.5f), 0.0f);
            }

            bool statusChanged = _lastRenderedPrecipStatus[i] != node.Status;
            _lastRenderedPrecipStatus[i] = node.Status;

            if (refreshLabels || statusChanged)
            {
                UpdatePrecipitatorTelemetryLabel(label, in node);
            }
        }

        for (int i = count; i < AlchemicalBrineCrystallizerEngine.MaxNodes; i++)
        {
            if (_precipUnitRoots[i] != null)
            {
                _precipUnitRoots[i]!.Visible = false;
            }
        }
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetAlchemicalBrineCrystallizersDebugLine()
    {
        AlchemicalBrineCrystallizerSnapshotBuffer? snap = LatestAlchemicalBrineCrystallizerSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Alchemical Brine Crystallizers: Offline";
        }

        CorePrecipSnapshotFrame s = snap.Summary;
        float tempC = SimulationConstants.KelvinToCelsius(s.MeanBrineTempK);

        return string.Format(
            CultureInfo.InvariantCulture,
            "Alchemical Brine Crystallizers: Basins={0} (Seed={1}, Grow={2}, Fouled={3}, Clean={4}) | Richness={5:F2} (Max={6:F2}) | Tang={7:F2} | Spark={8:F0} | T={9:F1}°C | Rate={10:F3} kg/s | Ore={11:F2} kg | Crust={12:P0} | Drag={13:F1} [/crystallize]",
            s.ActiveNodeCount,
            s.NucleatingNodeCount,
            s.PrecipitatingNodeCount,
            s.ScaleFouledNodeCount,
            s.DescaledNodeCount,
            s.MeanSupersaturationOmega,
            s.MaxSupersaturationOmega,
            s.MeanLocalPh,
            s.MeanRedoxPotentialMv,
            tempC,
            s.TotalPrecipitationRateKgPerSec,
            s.TotalRecoveredOreKg,
            s.MeanScaleFouling01,
            s.MeanHydraulicResistanceKpaSecPerKg);
    }

    /// <summary>
    /// Handles <c>/crystallize [status|place|descale|ph|harvest|inspect]</c> Command Chat directives
    /// for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleAlchemicalBrineCrystallizersCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/crystallize" && verb != "crystallize")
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
                float targetPh = AlchemicalBrineCrystallizerEngine.DefaultTargetPh;
                bool hasPh = false;

                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                    if (parts.Length >= 6 &&
                        float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedPh) &&
                        float.IsFinite(parsedPh))
                    {
                        targetPh = Math.Clamp(parsedPh, AlchemicalBrineCrystallizerEngine.MinPh, AlchemicalBrineCrystallizerEngine.MaxPh);
                        hasPh = true;
                    }
                }
                else if (parts.Length >= 3 &&
                         float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float singlePh) &&
                         float.IsFinite(singlePh))
                {
                    targetPh = Math.Clamp(singlePh, AlchemicalBrineCrystallizerEngine.MinPh, AlchemicalBrineCrystallizerEngine.MaxPh);
                    hasPh = true;
                }

                _pendingPrecipitatorRequests.Enqueue(new PrecipitatorCommandRequest(
                    PrecipitatorCommandKind.Place,
                    NodeId: 0u,
                    Position: targetPos,
                    FloatValue: targetPh,
                    HasExplicitPosition: hasCoords,
                    HasExplicitValue: hasPh));

                _commandChat?.AddLogMessage("[color=#80cbc4]⚗ Alchemical Brine Crystallizer:[/color] Sinter basin & crystal lattice placement queued.");
                TriggerAlertBanner("⚗ Brine Crystallizer Queued", 2.0f, new GColor(0.32f, 0.88f, 0.78f));
                return true;
            }

            case "descale":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                _pendingPrecipitatorRequests.Enqueue(new PrecipitatorCommandRequest(
                    PrecipitatorCommandKind.Descale,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: 0.0f,
                    HasExplicitPosition: false,
                    HasExplicitValue: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#a5d6a7]⚒ Crystallizer #{nodeId}:[/color] Crust-clogged crystal lattice descaling queued."
                    : "[color=#a5d6a7]⚒ Brine Crystallizers:[/color] Full-array crystal lattice descaling queued.");
                return true;
            }

            case "ph":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float ph) ||
                    !float.IsFinite(ph))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /crystallize ph <1.0..13.5> [nodeId]");
                    return true;
                }

                uint nodeId = 0u;
                if (parts.Length >= 4 && uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                float clampedPh = Math.Clamp(
                    ph,
                    AlchemicalBrineCrystallizerEngine.MinPh,
                    AlchemicalBrineCrystallizerEngine.MaxPh);

                _pendingPrecipitatorRequests.Enqueue(new PrecipitatorCommandRequest(
                    PrecipitatorCommandKind.SetPh,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: clampedPh,
                    HasExplicitPosition: false,
                    HasExplicitValue: true));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#80cbc4]⚗ Crystallizer #{nodeId}:[/color] Target brine tang set to {clampedPh:F2}."
                    : $"[color=#80cbc4]⚗ Brine Crystallizers:[/color] Global brine tang dosing set to {clampedPh:F2}.");
                return true;
            }

            case "harvest":
            {
                uint nodeId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    nodeId = parsedId;
                }

                float previewKg = 0.0f;
                AlchemicalBrineCrystallizerSnapshotBuffer? snap = LatestAlchemicalBrineCrystallizerSnapshot;
                if (snap != null && snap.Initialized)
                {
                    if (nodeId > 0u && TryFindSnapshotPrecipitatorNode(snap, nodeId, out AlchemicalBrineCrystallizerNode target))
                    {
                        previewKg = target.RecoveredOreKg;
                    }
                    else
                    {
                        previewKg = snap.Summary.TotalRecoveredOreKg;
                    }
                }

                _pendingPrecipitatorRequests.Enqueue(new PrecipitatorCommandRequest(
                    PrecipitatorCommandKind.Harvest,
                    NodeId: nodeId,
                    Position: default,
                    FloatValue: 0.0f,
                    HasExplicitPosition: false,
                    HasExplicitValue: false));

                _commandChat?.AddLogMessage(nodeId > 0u
                    ? $"[color=#ffd54f]⛏ Crystallizer #{nodeId}:[/color] Sinter ore harvest queued (~{previewKg:F2} kg)."
                    : $"[color=#ffd54f]⛏ Brine Crystallizers:[/color] Full sinter ore harvest queued (~{previewKg:F2} kg).");
                return true;
            }

            case "inspect":
            {
                AlchemicalBrineCrystallizerSnapshotBuffer? snap = LatestAlchemicalBrineCrystallizerSnapshot;
                if (snap == null || !snap.Initialized || snap.NodeCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]⚗ Brine Crystallizers:[/color] No active basins to inspect.");
                    return true;
                }

                uint requestedId = 0u;
                bool hasId = parts.Length >= 3 &&
                             uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedId);

                AlchemicalBrineCrystallizerNode inspected = default;
                bool found;
                if (hasId)
                {
                    found = TryFindSnapshotPrecipitatorNode(snap, requestedId, out inspected);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    found = TryFindNearestSnapshotPrecipitatorNode(snap, heroPos, out inspected);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]⚗ Crystallizer #{requestedId}:[/color] Basin not found.");
                    return true;
                }

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#80cbc4]🔍 Crystallizer #{0} [{1}][/color] @ ({2:F1},{3:F1},{4:F1}) | Ore={5}\n" +
                    "  Heat-Growth: T={6:F2}°C | Solute={7:F2} g/L | Cap={8:F2} g/L | Richness={9:F2} | RateMod={10:F2}\n" +
                    "  Alchemy: Tang={11:F2} (Target={12:F2}) | Spark={13:F0} | AlchemyMod={14:F2}\n" +
                    "  Sinter & Ore: Rate={15:F4} kg/s | Recovered={16:F2} kg (Harvested={17:F2} kg) | Cone={18:F2} kg\n" +
                    "  Hydraulics: Flow={19:F2} kg/s | Inlet={20:F1} kPa | Crust={21:P0} | Drag={22:F1} | Descales={23}",
                    inspected.NodeId, inspected.Status,
                    inspected.Position.X, inspected.Position.Y, inspected.Position.Z,
                    inspected.DominantOreMaterial,
                    inspected.BrineTempC, inspected.DissolvedSoluteGPerL, inspected.EquilibriumSolubilityGPerL,
                    inspected.SupersaturationOmega, inspected.ArrheniusRateFactor,
                    inspected.LocalPh, inspected.TargetPh, inspected.RedoxPotentialMv, inspected.PhRedoxFactor,
                    inspected.PrecipitationRateKgPerSec, inspected.RecoveredOreKg, inspected.TotalHarvestedOreKg, inspected.SinterConeMassKg,
                    inspected.BrineFlowKgPerSec, inspected.InletPressureKpa, inspected.ScaleFouling01,
                    inspected.HydraulicResistanceKpaSecPerKg, inspected.DescaleCount));
                return true;
            }

            case "status":
            default:
            {
                AlchemicalBrineCrystallizerSnapshotBuffer? snap = LatestAlchemicalBrineCrystallizerSnapshot;
                if (snap == null || !snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]⚗ Brine Crystallizers:[/color] Not yet initialized.");
                    return true;
                }

                CorePrecipSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#80cbc4]⚗ Alchemical Brine Crystallizers ({0} active, Seed={1}, Grow={2}, Fouled={3}, Clean={4}, Target Tang={5:F2}):[/color] " +
                    "MeanRich={6:F2} (Max={7:F2}) | Rate={8:F3} kg/s | Ore={9:F2} kg | Crust={10:P0} | T={11:F1}°C",
                    s.ActiveNodeCount, s.NucleatingNodeCount, s.PrecipitatingNodeCount, s.ScaleFouledNodeCount, s.DescaledNodeCount,
                    snap.GlobalTargetPh,
                    s.MeanSupersaturationOmega, s.MaxSupersaturationOmega,
                    s.TotalPrecipitationRateKgPerSec, s.TotalRecoveredOreKg,
                    s.MeanScaleFouling01,
                    SimulationConstants.KelvinToCelsius(s.MeanBrineTempK)));

                int limit = Math.Min(snap.NodeCount, 6);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly AlchemicalBrineCrystallizerNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • Basin #{0} [{1}] @ ({2:F1},{3:F1},{4:F1}): {5} | Rich={6:F2} | Tang={7:F1} | Ore={8:F2}kg | Crust={9:P0}",
                        n.NodeId, n.Status, n.Position.X, n.Position.Y, n.Position.Z,
                        n.DominantOreMaterial, n.SupersaturationOmega, n.LocalPh, n.RecoveredOreKg, n.ScaleFouling01));
                }

                return true;
            }
        }
    }

    private SVector3 ResolveProceduralPrecipitatorAnchor(float targetX, float targetZ)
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

    private void DrainPrecipitatorCommandsLocked(AlchemicalBrineCrystallizerEngine engine)
    {
        while (_pendingPrecipitatorRequests.TryDequeue(out PrecipitatorCommandRequest req))
        {
            switch (req.Kind)
            {
                case PrecipitatorCommandKind.Place:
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
                        placePos = ResolveProceduralPrecipitatorAnchor(heroPos.X - 2.5f, heroPos.Z + 2.5f);
                    }

                    float targetPh = req.HasExplicitValue ? req.FloatValue : engine.GlobalTargetPh;
                    engine.RegisterPrecipitator(placePos, targetPh);
                    break;
                }

                case PrecipitatorCommandKind.Descale:
                    if (req.NodeId > 0u)
                    {
                        engine.DescaleNode(req.NodeId);
                    }
                    else
                    {
                        engine.DescaleAll();
                    }
                    break;

                case PrecipitatorCommandKind.SetPh:
                    if (req.NodeId > 0u)
                    {
                        engine.SetUnitTargetPh(req.NodeId, req.FloatValue);
                    }
                    else
                    {
                        engine.SetTargetPh(req.FloatValue);
                    }
                    break;

                case PrecipitatorCommandKind.Harvest:
                    if (req.NodeId > 0u)
                    {
                        engine.HarvestRecoveredOre(req.NodeId);
                    }
                    else
                    {
                        engine.HarvestAllRecoveredOre();
                    }
                    break;
            }
        }
    }

    private StandardMaterial3D ResolveCrystalBaffleMaterial(AlchemicalBrineCrystallizerStatus status) =>
        status switch
        {
            AlchemicalBrineCrystallizerStatus.Precipitating => _precipMatCrystalPrecipitating!,
            AlchemicalBrineCrystallizerStatus.Nucleating => _precipMatCrystalNucleating!,
            AlchemicalBrineCrystallizerStatus.ScaleFouled => _precipMatCrystalFouled!,
            AlchemicalBrineCrystallizerStatus.Descaled => _precipMatCrystalDescaled!,
            _ => _precipMatCrystalIdle!
        };

    private static void UpdatePrecipitatorTelemetryLabel(Label3D label, in AlchemicalBrineCrystallizerNode node)
    {
        if (node.IsScaleFouled)
        {
            label.Modulate = new GColor(1.0f, 0.42f, 0.24f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "CRYSTALLIZER #{0} [CRUST FOULED {1:P0}]\nDrag={2:F1} | Ore={3:F2}kg | /crystallize descale {0}",
                node.NodeId, node.ScaleFouling01, node.HydraulicResistanceKpaSecPerKg, node.RecoveredOreKg);
            return;
        }

        label.Modulate = node.Status switch
        {
            AlchemicalBrineCrystallizerStatus.Precipitating => new GColor(0.32f, 0.96f, 0.72f),
            AlchemicalBrineCrystallizerStatus.Nucleating => new GColor(0.42f, 0.88f, 1.0f),
            AlchemicalBrineCrystallizerStatus.Descaled => new GColor(0.74f, 1.0f, 0.56f),
            _ => new GColor(0.76f, 0.82f, 0.86f)
        };

        label.Text = string.Format(
            CultureInfo.InvariantCulture,
            "CRYSTALLIZER #{0} [{1}] {2}\nRich={3:F2} ({4:F2}/{5:F2}) | Tang={6:F1} | Spark={7:F0}\nRate={8:F3}kg/s | Ore={9:F2}kg | Crust={10:P0}",
            node.NodeId,
            node.Status,
            node.DominantOreMaterial,
            node.SupersaturationOmega,
            node.DissolvedSoluteGPerL,
            node.EquilibriumSolubilityGPerL,
            node.LocalPh,
            node.RedoxPotentialMv,
            node.PrecipitationRateKgPerSec,
            node.RecoveredOreKg,
            node.ScaleFouling01);
    }

    private static bool TryFindSnapshotPrecipitatorNode(
        AlchemicalBrineCrystallizerSnapshotBuffer snap,
        uint nodeId,
        out AlchemicalBrineCrystallizerNode node)
    {
        int count = Math.Min(snap.NodeCount, AlchemicalBrineCrystallizerEngine.MaxNodes);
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

    private static bool TryFindNearestSnapshotPrecipitatorNode(
        AlchemicalBrineCrystallizerSnapshotBuffer snap,
        SVector3 pos,
        out AlchemicalBrineCrystallizerNode node)
    {
        int count = Math.Min(snap.NodeCount, AlchemicalBrineCrystallizerEngine.MaxNodes);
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

    private void EnsurePrecipitatorVisuals()
    {
        if (_precipRoot != null && IsInstanceValid(_precipRoot))
        {
            return;
        }

        if (!IsInsideTree())
        {
            return;
        }

        _precipRoot = new Node3D { Name = "AlchemicalBrineCrystallizersRoot", Visible = false };
        AddChild(_precipRoot);

        _precipBasinMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildPrecipitatorBasinMicroVoxels());
        _precipSinterConeMesh ??= BuildHydrothermalSinterConeArrayMesh();
        _precipCrystalBafflesMesh ??= BuildCrystalBafflesArrayMesh();

        _precipMatBasinIdle ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.25f,
            Roughness = 0.65f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _precipMatBasinActive ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.16f, 0.72f, 0.56f),
            EmissionEnergyMultiplier = 0.22f,
            Metallic = 0.30f,
            Roughness = 0.42f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _precipMatBasinFouled ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.88f, 0.45f, 0.16f),
            EmissionEnergyMultiplier = 0.38f,
            Metallic = 0.18f,
            Roughness = 0.78f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _precipMatSinterTravertine ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.12f,
            Roughness = 0.72f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _precipMatSinterFouled ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.92f, 0.62f, 0.28f),
            EmissionEnergyMultiplier = 0.28f,
            Metallic = 0.08f,
            Roughness = 0.88f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _precipMatCrystalIdle ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.20f,
            Roughness = 0.38f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _precipMatCrystalNucleating ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.28f, 0.82f, 0.96f),
            EmissionEnergyMultiplier = 0.48f,
            Metallic = 0.30f,
            Roughness = 0.22f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _precipMatCrystalPrecipitating ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.22f, 0.95f, 0.62f),
            EmissionEnergyMultiplier = 0.78f,
            Metallic = 0.36f,
            Roughness = 0.16f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _precipMatCrystalFouled ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.96f, 0.36f, 0.16f),
            EmissionEnergyMultiplier = 0.62f,
            Metallic = 0.14f,
            Roughness = 0.82f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _precipMatCrystalDescaled ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.62f, 0.98f, 0.48f),
            EmissionEnergyMultiplier = 0.55f,
            Metallic = 0.38f,
            Roughness = 0.20f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < AlchemicalBrineCrystallizerEngine.MaxNodes; i++)
        {
            var unitRoot = new Node3D { Name = $"MineralPrecipUnit_{i}", Visible = false };
            var basin = new MeshInstance3D
            {
                Name = $"MineralBasin_{i}",
                Mesh = _precipBasinMesh,
                MaterialOverride = _precipMatBasinIdle
            };
            var cone = new MeshInstance3D
            {
                Name = $"SinterCone_{i}",
                Mesh = _precipSinterConeMesh,
                MaterialOverride = _precipMatSinterTravertine,
                Position = new GVector3(0.0f, 0.26f, 0.0f)
            };
            var baffles = new MeshInstance3D
            {
                Name = $"CrystalBaffles_{i}",
                Mesh = _precipCrystalBafflesMesh,
                MaterialOverride = _precipMatCrystalIdle,
                Position = new GVector3(0.0f, 0.56f, 0.0f)
            };
            var label = new Label3D
            {
                Name = $"PrecipTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 2.05f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 22,
                OutlineSize = 5,
                NoDepthTest = false
            };

            unitRoot.AddChild(basin);
            unitRoot.AddChild(cone);
            unitRoot.AddChild(baffles);
            unitRoot.AddChild(label);
            _precipRoot.AddChild(unitRoot);

            _precipUnitRoots[i] = unitRoot;
            _precipBasinMeshes[i] = basin;
            _precipConeMeshes[i] = cone;
            _precipBaffleMeshes[i] = baffles;
            _precipUnitLabels[i] = label;
        }
    }

    private static ToolMicroVoxel[] BuildPrecipitatorBasinMicroVoxels() => new[]
    {
        // Stepped basalt & limestone mineral catching basin floor
        new ToolMicroVoxel(new SVector3(0.0f, 0.08f, 0.0f), new SVector3(1.18f, 0.16f, 1.18f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockBasalt),
        new ToolMicroVoxel(new SVector3(0.0f, 0.20f, 0.0f), new SVector3(0.96f, 0.10f, 0.96f), 0xFF4B5B66u, MaterialId.RockLimestone),
        // Four raised basin rim walls forming brine retention weir
        new ToolMicroVoxel(new SVector3(0.0f, 0.30f, -0.44f), new SVector3(0.96f, 0.16f, 0.10f), 0xFF7D8C96u, MaterialId.RockLimestone),
        new ToolMicroVoxel(new SVector3(0.0f, 0.30f, 0.44f), new SVector3(0.96f, 0.16f, 0.10f), 0xFF7D8C96u, MaterialId.RockLimestone),
        new ToolMicroVoxel(new SVector3(-0.44f, 0.30f, 0.0f), new SVector3(0.10f, 0.16f, 0.78f), 0xFF6B7A84u, MaterialId.RockLimestone),
        new ToolMicroVoxel(new SVector3(0.44f, 0.30f, 0.0f), new SVector3(0.10f, 0.16f, 0.78f), 0xFF6B7A84u, MaterialId.RockLimestone),
        // Bronze pH reagent dosing manifold & hydrothermal brine intake spigot
        new ToolMicroVoxel(new SVector3(-0.52f, 0.42f, 0.0f), new SVector3(0.14f, 0.30f, 0.18f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalBronze),
        new ToolMicroVoxel(new SVector3(0.52f, 0.42f, 0.0f), new SVector3(0.14f, 0.30f, 0.18f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalCopper)
    };

    /// <summary>
    /// Builds a stepped 3-tier octagonal hydrothermal travertine sinter cone with a hollow throat
    /// as a strict Godot 4 CW-wound <see cref="ArrayMesh"/> compatible with <see cref="BaseMaterial3D.CullModeEnum.Back"/>.
    /// </summary>
    private static ArrayMesh BuildHydrothermalSinterConeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor baseSide = new(0.68f, 0.58f, 0.46f);
        GColor midSide = new(0.76f, 0.68f, 0.54f);
        GColor topSide = new(0.84f, 0.78f, 0.64f);
        GColor terraceTop = new(0.90f, 0.85f, 0.72f);
        GColor innerThroat = new(0.42f, 0.46f, 0.38f);
        GColor bottomColor = new(0.36f, 0.30f, 0.24f);

        // Tier 1 (base sinter apron): y 0.00 -> 0.24, outer r 0.44 -> 0.36
        AddPrecipCwOctagonalFrustum(st, 0.00f, 0.24f, 0.44f, 0.36f, baseSide, terraceTop, bottomColor, capTop: true, capBottom: true);
        // Tier 2 (mid travertine collar): y 0.24 -> 0.50, outer r 0.33 -> 0.24
        AddPrecipCwOctagonalFrustum(st, 0.24f, 0.50f, 0.33f, 0.24f, midSide, terraceTop, bottomColor, capTop: true, capBottom: false);
        // Tier 3 (upper sinter chimney): y 0.50 -> 0.76, outer r 0.22 -> 0.14
        AddPrecipCwOctagonalFrustum(st, 0.50f, 0.76f, 0.22f, 0.14f, topSide, terraceTop, bottomColor, capTop: false, capBottom: false);

        // Top annular crater rim & inner vent throat (r_inner = 0.08 -> 0.14)
        const int Sides = 8;
        const float yTop = 0.76f;
        const float yThroatBottom = 0.42f;
        const float rOuterTop = 0.14f;
        const float rInner = 0.08f;

        for (int s = 0; s < Sides; s++)
        {
            float a0 = (s / (float)Sides) * MathF.Tau;
            float a1 = ((s + 1) / (float)Sides) * MathF.Tau;
            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);

            GVector3 o0 = new(c0 * rOuterTop, yTop, s0 * rOuterTop);
            GVector3 o1 = new(c1 * rOuterTop, yTop, s1 * rOuterTop);
            GVector3 i0 = new(c0 * rInner, yTop, s0 * rInner);
            GVector3 i1 = new(c1 * rInner, yTop, s1 * rInner);

            AddPrecipCwQuad(st, o0, o1, i1, i0, GVector3.Up, terraceTop);

            // Inner throat wall faces inward toward (0, y, 0)
            GVector3 b0 = new(c0 * rInner, yThroatBottom, s0 * rInner);
            GVector3 b1 = new(c1 * rInner, yThroatBottom, s1 * rInner);
            GVector3 inwardNormal = new(-MathF.Cos((a0 + a1) * 0.5f), 0.0f, -MathF.Sin((a0 + a1) * 0.5f));
            AddPrecipCwQuad(st, i0, i1, b1, b0, inwardNormal, innerThroat);
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds 6 radial mineral crystal baffle blades and central seed spire
    /// as a strict Godot 4 CW-wound <see cref="ArrayMesh"/> compatible with <see cref="BaseMaterial3D.CullModeEnum.Back"/>.
    /// </summary>
    private static ArrayMesh BuildCrystalBafflesArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor crystalTip = new(0.68f, 0.96f, 0.86f);
        GColor crystalSide = new(0.32f, 0.78f, 0.68f);
        GColor crystalBase = new(0.18f, 0.46f, 0.42f);

        // Central hexagonal mineral crystal spire rising from the sinter throat
        AddPrecipCwOctagonalFrustum(st, 0.00f, 0.48f, 0.075f, 0.032f, crystalSide, crystalTip, crystalBase, capTop: true, capBottom: true);

        // 6 radial crystal baffle plates angled outward around the cone throat
        const int BaffleCount = 6;
        for (int i = 0; i < BaffleCount; i++)
        {
            float angle = (i / (float)BaffleCount) * MathF.Tau;
            GVector3 radial = new(MathF.Cos(angle), 0.0f, MathF.Sin(angle));
            GVector3 tangent = new(-radial.Z, 0.0f, radial.X);

            GVector3 baseCenter = radial * 0.14f + new GVector3(0.0f, 0.12f, 0.0f);
            GVector3 tipCenter = radial * 0.28f + new GVector3(0.0f, 0.44f, 0.0f);
            float halfThick = 0.022f;
            float halfWidth = 0.068f;

            GVector3 b00 = baseCenter - (tangent * halfThick) - (radial * halfWidth * 0.5f);
            GVector3 b10 = baseCenter + (tangent * halfThick) - (radial * halfWidth * 0.5f);
            GVector3 b11 = baseCenter + (tangent * halfThick) + (radial * halfWidth * 0.5f);
            GVector3 b01 = baseCenter - (tangent * halfThick) + (radial * halfWidth * 0.5f);

            GVector3 t00 = tipCenter - (tangent * halfThick * 0.7f) - (radial * halfWidth * 0.3f);
            GVector3 t10 = tipCenter + (tangent * halfThick * 0.7f) - (radial * halfWidth * 0.3f);
            GVector3 t11 = tipCenter + (tangent * halfThick * 0.7f) + (radial * halfWidth * 0.3f);
            GVector3 t01 = tipCenter - (tangent * halfThick * 0.7f) + (radial * halfWidth * 0.3f);

            AddPrecipCwQuad(st, t00, t10, t11, t01, GVector3.Up, crystalTip);
            AddPrecipCwQuad(st, b01, b11, b10, b00, GVector3.Down, crystalBase);
            AddPrecipCwQuad(st, t00, t01, b01, b00, -tangent, crystalSide);
            AddPrecipCwQuad(st, t11, t10, b10, b11, tangent, crystalSide);
            AddPrecipCwQuad(st, t01, t11, b11, b01, radial, crystalSide);
            AddPrecipCwQuad(st, t10, t00, b00, b10, -radial, crystalSide);
        }

        return st.Commit();
    }

    private static void AddPrecipCwOctagonalFrustum(
        SurfaceTool st,
        float yBottom,
        float yTop,
        float rBottom,
        float rTop,
        GColor sideColor,
        GColor topColor,
        GColor bottomColor,
        bool capTop,
        bool capBottom)
    {
        const int Sides = 8;
        GVector3 topCenter = new(0.0f, yTop, 0.0f);
        GVector3 bottomCenter = new(0.0f, yBottom, 0.0f);

        for (int s = 0; s < Sides; s++)
        {
            float a0 = (s / (float)Sides) * MathF.Tau;
            float a1 = ((s + 1) / (float)Sides) * MathF.Tau;
            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);

            GVector3 b0 = new(c0 * rBottom, yBottom, s0 * rBottom);
            GVector3 b1 = new(c1 * rBottom, yBottom, s1 * rBottom);
            GVector3 t0 = new(c0 * rTop, yTop, s0 * rTop);
            GVector3 t1 = new(c1 * rTop, yTop, s1 * rTop);

            float midA = (a0 + a1) * 0.5f;
            GVector3 outwardNormal = new GVector3(MathF.Cos(midA), 0.35f, MathF.Sin(midA)).Normalized();
            AddPrecipCwQuad(st, t0, t1, b1, b0, outwardNormal, sideColor);

            if (capTop)
            {
                AddPrecipCwTriangle(st, topCenter, t0, t1, GVector3.Up, topColor);
            }

            if (capBottom)
            {
                AddPrecipCwTriangle(st, bottomCenter, b1, b0, GVector3.Down, bottomColor);
            }
        }
    }

    private static void AddPrecipCwQuad(
        SurfaceTool st,
        GVector3 a,
        GVector3 b,
        GVector3 c,
        GVector3 d,
        GVector3 outwardNormal,
        GColor color)
    {
        // Godot 4 CW front-face check: cross(b - a, c - a) points opposite to outwardNormal
        GVector3 cross = (b - a).Cross(c - a);
        st.SetNormal(outwardNormal);
        st.SetColor(color);
        if (cross.Dot(outwardNormal) <= 0.0f)
        {
            st.AddVertex(a);
            st.AddVertex(b);
            st.AddVertex(c);

            st.SetNormal(outwardNormal);
            st.SetColor(color);
            st.AddVertex(a);
            st.AddVertex(c);
            st.AddVertex(d);
        }
        else
        {
            st.AddVertex(a);
            st.AddVertex(c);
            st.AddVertex(b);

            st.SetNormal(outwardNormal);
            st.SetColor(color);
            st.AddVertex(a);
            st.AddVertex(d);
            st.AddVertex(c);
        }
    }

    private static void AddPrecipCwTriangle(
        SurfaceTool st,
        GVector3 a,
        GVector3 b,
        GVector3 c,
        GVector3 outwardNormal,
        GColor color)
    {
        GVector3 cross = (b - a).Cross(c - a);
        st.SetNormal(outwardNormal);
        st.SetColor(color);
        if (cross.Dot(outwardNormal) <= 0.0f)
        {
            st.AddVertex(a);
            st.AddVertex(b);
            st.AddVertex(c);
        }
        else
        {
            st.AddVertex(a);
            st.AddVertex(c);
            st.AddVertex(b);
        }
    }
}
