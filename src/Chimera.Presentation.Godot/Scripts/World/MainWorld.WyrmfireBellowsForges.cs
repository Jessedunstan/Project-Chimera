using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreWyrmfireFrame = Chimera.Core.Physics.WyrmfireBellowsForgeSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="WyrmfireBellowsForgeEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> dwarven hearth plinths, twin opposing leather bellows chambers, runic tuyere
/// nozzles, mithril crucibles, and slag-quench / flare-back halos (strict
/// <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-forge <see cref="Label3D"/> hearth/crucible telemetry, exposes an F3 debug line,
/// and handles <c>/wyrmfire [status|place|pump|charge|tap|quench|flare|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum WyrmfireCommandKind : byte
    {
        Place = 0,
        SetGlobalDrive = 1,
        SetNodeDrive = 2,
        ChargeAll = 3,
        TapNode = 4,
        TapAll = 5,
        QuenchNode = 6,
        QuenchAll = 7,
        TriggerFlare = 8,
        Reset = 9
    }

    private readonly record struct WyrmfireCommandRequest(
        WyrmfireCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 DraftDirection,
        float FloatValueA,
        float FloatValueB,
        WyrmfireForgeRig RigMode);

    private readonly object _wyrmfireLock = new();
    private WyrmfireBellowsForgeEngine? _wyrmfireEngine;
    private DoubleBufferedSnapshot<WyrmfireBellowsForgeSnapshotBuffer>? _wyrmfireSnapshotBuffer;
    private readonly ConcurrentQueue<WyrmfireCommandRequest> _pendingWyrmfireRequests = new();
    private bool _wyrmfireInitialized;

    private Node3D? _wyrmfireRoot;
    private ArrayMesh? _wyrmfirePlinthMesh;
    private ArrayMesh? _wyrmfireBellowsMesh;
    private ArrayMesh? _wyrmfireTuyereMesh;
    private ArrayMesh? _wyrmfireCrucibleMesh;
    private ArrayMesh? _wyrmfireHaloMesh;

    private StandardMaterial3D? _wyrmfireMatBasalt;
    private StandardMaterial3D? _wyrmfireMatLeather;
    private StandardMaterial3D? _wyrmfireMatIron;
    private StandardMaterial3D? _wyrmfireMatCold;
    private StandardMaterial3D? _wyrmfireMatCombusting;
    private StandardMaterial3D? _wyrmfireMatSmelting;
    private StandardMaterial3D? _wyrmfireMatReadyToTap;
    private StandardMaterial3D? _wyrmfireMatQuenchSteam;
    private StandardMaterial3D? _wyrmfireMatFlareBack;

    private readonly Node3D?[] _wyrmfireForgeRoots = new Node3D?[WyrmfireBellowsForgeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _wyrmfirePlinthMeshes = new MeshInstance3D?[WyrmfireBellowsForgeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _wyrmfireLeftBellowsMeshes = new MeshInstance3D?[WyrmfireBellowsForgeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _wyrmfireRightBellowsMeshes = new MeshInstance3D?[WyrmfireBellowsForgeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _wyrmfireTuyereMeshes = new MeshInstance3D?[WyrmfireBellowsForgeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _wyrmfireCrucibleMeshes = new MeshInstance3D?[WyrmfireBellowsForgeEngine.MaxNodes];
    private readonly MeshInstance3D?[] _wyrmfireHaloMeshes = new MeshInstance3D?[WyrmfireBellowsForgeEngine.MaxNodes];
    private readonly Label3D?[] _wyrmfireForgeLabels = new Label3D?[WyrmfireBellowsForgeEngine.MaxNodes];
    private readonly WyrmfireForgeStatus[] _lastRenderedWyrmfireStatus =
        new WyrmfireForgeStatus[WyrmfireBellowsForgeEngine.MaxNodes];
    private ulong _lastWyrmfireLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<WyrmfireBellowsForgeSnapshotBuffer>? WyrmfireBellowsForgeSnapshotBuffer =>
        _wyrmfireSnapshotBuffer;

    public WyrmfireBellowsForgeSnapshotBuffer? LatestWyrmfireBellowsForgeSnapshot =>
        _wyrmfireSnapshotBuffer?.Current;

    public void InitializeWyrmfireBellowsForges()
    {
        SVector3 anchorA = ResolveProceduralWyrmfireAnchor(_shelterCenterPos.X + 10.0f, _shelterCenterPos.Z + 8.0f);
        SVector3 anchorB = ResolveProceduralWyrmfireAnchor(_shelterCenterPos.X + 16.0f, _shelterCenterPos.Z + 8.0f);

        lock (_wyrmfireLock)
        {
            _wyrmfireEngine ??= new WyrmfireBellowsForgeEngine();
            _wyrmfireEngine.Reset();
            _wyrmfireEngine.AttachFluxBus(_causalFluxBus);
            _wyrmfireEngine.AttachDfThermodynamics(_workOrderDfThermo);

            _wyrmfireEngine.RegisterForge(
                anchorA,
                SVector3.UnitX,
                initialFuelKg: 28.0f,
                initialMithrilOreKg: 14.0f,
                bellowsDrive01: 1.0f,
                rigMode: WyrmfireForgeRig.TwinLeatherBellows,
                initialEmberTempK: 1380.0f);

            _wyrmfireEngine.RegisterForge(
                anchorB,
                SVector3.UnitZ,
                initialFuelKg: 34.0f,
                initialMithrilOreKg: 18.0f,
                bellowsDrive01: 1.25f,
                rigMode: WyrmfireForgeRig.RunicWyrmHearth,
                initialEmberTempK: 1760.0f);

            _wyrmfireEngine.Step(0UL, _voxelWorld, _workOrderDfThermo, _causalFluxBus);
            _wyrmfireSnapshotBuffer = _wyrmfireEngine.SnapshotBuffer;
            _wyrmfireInitialized = true;
        }
    }

    public void StepWyrmfireBellowsForges(ulong microTick)
    {
        if (!_wyrmfireInitialized)
        {
            InitializeWyrmfireBellowsForges();
        }

        lock (_wyrmfireLock)
        {
            if (_wyrmfireEngine == null)
            {
                return;
            }

            while (_pendingWyrmfireRequests.TryDequeue(out WyrmfireCommandRequest req))
            {
                ApplyWyrmfireCommand(req);
            }

            _wyrmfireEngine.Step(microTick, _voxelWorld, _workOrderDfThermo, _causalFluxBus);
            _wyrmfireSnapshotBuffer = _wyrmfireEngine.SnapshotBuffer;
        }
    }

    public void UpdateWyrmfireBellowsForgesPresentation()
    {
        WyrmfireBellowsForgeSnapshotBuffer? snap = _wyrmfireSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureWyrmfireVisualRoot();
        if (_wyrmfireRoot == null || _wyrmfirePlinthMesh == null || _wyrmfireBellowsMesh == null ||
            _wyrmfireTuyereMesh == null || _wyrmfireCrucibleMesh == null || _wyrmfireHaloMesh == null)
        {
            return;
        }

        bool refreshLabels = _lastWyrmfireLabelRefreshTick == ulong.MaxValue ||
                             snap.Frame.MicroTickIndex - _lastWyrmfireLabelRefreshTick >= 15UL;
        if (refreshLabels)
        {
            _lastWyrmfireLabelRefreshTick = snap.Frame.MicroTickIndex;
        }

        for (int i = 0; i < WyrmfireBellowsForgeEngine.MaxNodes; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_wyrmfireForgeRoots[i] != null)
                {
                    _wyrmfireForgeRoots[i]!.Visible = false;
                }
                continue;
            }

            ref readonly WyrmfireBellowsForgeNode node = ref snap.Nodes[i];
            EnsureWyrmfireForgeVisual(i);
            Node3D root = _wyrmfireForgeRoots[i]!;
            root.Visible = true;
            root.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            float yaw = MathF.Atan2(node.DraftDirection.X, node.DraftDirection.Z);
            root.Rotation = new GVector3(0.0f, yaw, 0.0f);

            // Animate twin opposing leather bellows chambers based on continuous compression state
            MeshInstance3D leftBellows = _wyrmfireLeftBellowsMeshes[i]!;
            MeshInstance3D rightBellows = _wyrmfireRightBellowsMeshes[i]!;
            float leftHeight = 1.25f - (0.62f * node.LeftBellowsCompression01);
            float rightHeight = 1.25f - (0.62f * node.RightBellowsCompression01);
            leftBellows.Scale = new GVector3(1.0f, Math.Clamp(leftHeight, 0.48f, 1.30f), 1.0f);
            rightBellows.Scale = new GVector3(1.0f, Math.Clamp(rightHeight, 0.48f, 1.30f), 1.0f);

            // Update crucible & tuyere materials on status transition
            MeshInstance3D crucible = _wyrmfireCrucibleMeshes[i]!;
            MeshInstance3D tuyere = _wyrmfireTuyereMeshes[i]!;
            if (_lastRenderedWyrmfireStatus[i] != node.Status)
            {
                crucible.MaterialOverride = SelectWyrmfireCrucibleMaterial(node.Status);
                tuyere.MaterialOverride = node.IsFlaringBack ? _wyrmfireMatFlareBack : _wyrmfireMatIron;
                _lastRenderedWyrmfireStatus[i] = node.Status;
            }

            // Show quench steam / flare-back ring halo when venting or quenching
            MeshInstance3D halo = _wyrmfireHaloMeshes[i]!;
            halo.Visible = node.IsFlaringBack || node.IsQuenchingSlag;
            if (halo.Visible)
            {
                float pulse = 1.0f + (0.14f * MathF.Sin((snap.Frame.MicroTickIndex * 0.24f) + node.NodeId));
                halo.Scale = new GVector3(pulse, 1.0f, pulse);
                halo.Rotation = new GVector3(0.0f, snap.Frame.MicroTickIndex * 0.09f, 0.0f);
                halo.MaterialOverride = node.IsFlaringBack ? _wyrmfireMatFlareBack : _wyrmfireMatQuenchSteam;
            }

            if (refreshLabels && _wyrmfireForgeLabels[i] != null)
            {
                _wyrmfireForgeLabels[i]!.Text =
                    $"WYRMFIRE FORGE #{node.NodeId} [{node.Status}]\n" +
                    $"Draft={node.BellowsAirflowM3S:F2} m3/s | O2={node.CavernOxygen01 * 100.0f:F0}% | BackP={node.TuyereBackPressure01:F2}\n" +
                    $"Ember={node.EmberBedTempC:F0}°C | Crucible={node.CrucibleTempC:F0}°C | Fuel={node.FuelMassKg:F1}kg\n" +
                    $"Ore={node.MithrilOreMassKg:F1}kg | Molten={node.MoltenMithrilKg:F1}kg | Slag={node.MoltenSlagKg:F1}kg | Flares={node.FlareBackCount}";
            }
        }
    }

    public string GetWyrmfireBellowsForgeDebugText()
    {
        WyrmfireBellowsForgeSnapshotBuffer? snap = LatestWyrmfireBellowsForgeSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "Wyrmfire Bellows Forges: Offline";
        }

        CoreWyrmfireFrame f = snap.Frame;
        return $"Wyrmfire Bellows Forges: {f.ActiveNodeCount} (Burn:{f.CombustingCount} Smelt:{f.SmeltingCount} Tap:{f.ReadyToTapCount} Quench:{f.QuenchingCount} Flare:{f.FlareBackCount}) | " +
               $"Draft: {f.TotalAirflowM3S:F2} m3/s | O2: {f.MeanCavernOxygen01 * 100.0f:F0}% | " +
               $"Ember: {SimulationConstants.KelvinToCelsius(f.MeanEmberBedTempK):F0}°C | Crucible: {SimulationConstants.KelvinToCelsius(f.MeanCrucibleTempK):F0}°C | " +
               $"Mithril: {f.TotalMoltenMithrilKg:F1}kg molten / {f.TotalTappedMithrilKg:F1}kg tapped [/wyrmfire]";
    }

    public bool HandleWyrmfireBellowsForgeCommand(string[] parts)
    {
        if (parts.Length == 0)
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#ff9844]{GetWyrmfireBellowsForgeDebugText()}[/color]");
                return true;

            case "place":
                SVector3 pos = _cameraController != null
                    ? ResolveProceduralWyrmfireAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z + 2.5f)
                    : ResolveProceduralWyrmfireAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z + 10.0f);
                WyrmfireForgeRig rig = parts.Length >= 3 && parts[2].Equals("wyrmhearth", StringComparison.OrdinalIgnoreCase)
                    ? WyrmfireForgeRig.RunicWyrmHearth
                    : WyrmfireForgeRig.TwinLeatherBellows;
                _pendingWyrmfireRequests.Enqueue(new WyrmfireCommandRequest(
                    WyrmfireCommandKind.Place,
                    0u,
                    pos,
                    SVector3.UnitX,
                    WyrmfireBellowsForgeEngine.DefaultBellowsDrive01,
                    0.0f,
                    rig));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued Wyrmfire Bellows Forge placement ({rig}).[/color]");
                return true;

            case "pump":
                if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float drive))
                {
                    if (parts.Length >= 4 && uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint pumpId) && pumpId > 0u)
                    {
                        _pendingWyrmfireRequests.Enqueue(new WyrmfireCommandRequest(
                            WyrmfireCommandKind.SetNodeDrive,
                            pumpId,
                            SVector3.Zero,
                            SVector3.UnitX,
                            drive,
                            0.0f,
                            WyrmfireForgeRig.TwinLeatherBellows));
                        _commandChat?.AddLogMessage($"[color=#88ff88]Queued bellows draft drive {drive:F2} for forge #{pumpId}.[/color]");
                    }
                    else
                    {
                        _pendingWyrmfireRequests.Enqueue(new WyrmfireCommandRequest(
                            WyrmfireCommandKind.SetGlobalDrive,
                            0u,
                            SVector3.Zero,
                            SVector3.UnitX,
                            drive,
                            0.0f,
                            WyrmfireForgeRig.TwinLeatherBellows));
                        _commandChat?.AddLogMessage($"[color=#88ff88]Queued global twin-bellows draft drive {drive:F2}.[/color]");
                    }
                    return true;
                }
                break;

            case "charge":
                float addFuel = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float fVal)
                    ? fVal
                    : 15.0f;
                float addOre = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float oVal)
                    ? oVal
                    : 10.0f;
                _pendingWyrmfireRequests.Enqueue(new WyrmfireCommandRequest(
                    WyrmfireCommandKind.ChargeAll,
                    0u,
                    SVector3.Zero,
                    SVector3.UnitX,
                    addFuel,
                    addOre,
                    WyrmfireForgeRig.TwinLeatherBellows));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued hearth coal (+{addFuel:F1}kg) and mithril ore (+{addOre:F1}kg) charge.[/color]");
                return true;

            case "tap":
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint tapId) && tapId > 0u)
                {
                    _pendingWyrmfireRequests.Enqueue(new WyrmfireCommandRequest(
                        WyrmfireCommandKind.TapNode,
                        tapId,
                        SVector3.Zero,
                        SVector3.UnitX,
                        0.0f,
                        0.0f,
                        WyrmfireForgeRig.TwinLeatherBellows));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued mithril crucible tap for forge #{tapId}.[/color]");
                }
                else
                {
                    _pendingWyrmfireRequests.Enqueue(new WyrmfireCommandRequest(
                        WyrmfireCommandKind.TapAll,
                        0u,
                        SVector3.Zero,
                        SVector3.UnitX,
                        0.0f,
                        0.0f,
                        WyrmfireForgeRig.TwinLeatherBellows));
                    _commandChat?.AddLogMessage("[color=#88ff88]Queued mithril crucible tap across all ready forges.[/color]");
                }
                return true;

            case "quench":
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint qId) && qId > 0u)
                {
                    _pendingWyrmfireRequests.Enqueue(new WyrmfireCommandRequest(
                        WyrmfireCommandKind.QuenchNode,
                        qId,
                        SVector3.Zero,
                        SVector3.UnitX,
                        0.0f,
                        0.0f,
                        WyrmfireForgeRig.TwinLeatherBellows));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued slag quench for forge #{qId}.[/color]");
                }
                else
                {
                    _pendingWyrmfireRequests.Enqueue(new WyrmfireCommandRequest(
                        WyrmfireCommandKind.QuenchAll,
                        0u,
                        SVector3.Zero,
                        SVector3.UnitX,
                        0.0f,
                        0.0f,
                        WyrmfireForgeRig.TwinLeatherBellows));
                    _commandChat?.AddLogMessage("[color=#88ff88]Queued slag quenching across all active forges.[/color]");
                }
                return true;

            case "flare":
                uint flareId = parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedFlareId) && parsedFlareId > 0u
                    ? parsedFlareId
                    : 1u;
                _pendingWyrmfireRequests.Enqueue(new WyrmfireCommandRequest(
                    WyrmfireCommandKind.TriggerFlare,
                    flareId,
                    SVector3.Zero,
                    SVector3.UnitX,
                    0.0f,
                    0.0f,
                    WyrmfireForgeRig.TwinLeatherBellows));
                _commandChat?.AddLogMessage($"[color=#ffaa44]Queued runic tuyere flare-back surge for forge #{flareId}.[/color]");
                return true;

            case "reset":
                _pendingWyrmfireRequests.Enqueue(new WyrmfireCommandRequest(
                    WyrmfireCommandKind.Reset,
                    0u,
                    SVector3.Zero,
                    SVector3.UnitX,
                    0.0f,
                    0.0f,
                    WyrmfireForgeRig.TwinLeatherBellows));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued Wyrmfire Bellows Forges reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /wyrmfire [status|place [bellows|wyrmhearth]|pump <0..2> [id]|charge [fuelKg] [oreKg]|tap [id]|quench [id]|flare [id]|reset][/color]");
        return true;
    }

    private void ApplyWyrmfireCommand(WyrmfireCommandRequest req)
    {
        if (_wyrmfireEngine == null)
        {
            return;
        }

        switch (req.Kind)
        {
            case WyrmfireCommandKind.Place:
                _wyrmfireEngine.RegisterForge(
                    req.Position,
                    req.DraftDirection,
                    WyrmfireBellowsForgeEngine.DefaultFuelMassKg,
                    WyrmfireBellowsForgeEngine.DefaultMithrilOreKg,
                    req.FloatValueA,
                    req.RigMode);
                break;
            case WyrmfireCommandKind.SetGlobalDrive:
                _wyrmfireEngine.SetGlobalBellowsDrive(req.FloatValueA);
                break;
            case WyrmfireCommandKind.SetNodeDrive:
                _wyrmfireEngine.TrySetBellowsDrive(req.NodeId, req.FloatValueA);
                break;
            case WyrmfireCommandKind.ChargeAll:
                _wyrmfireEngine.ChargeAllForges(req.FloatValueA, req.FloatValueB);
                break;
            case WyrmfireCommandKind.TapNode:
                _wyrmfireEngine.TryTapCrucible(req.NodeId);
                break;
            case WyrmfireCommandKind.TapAll:
                _wyrmfireEngine.TapAllReadyCrucibles();
                break;
            case WyrmfireCommandKind.QuenchNode:
                _wyrmfireEngine.TryQuenchSlag(req.NodeId);
                break;
            case WyrmfireCommandKind.QuenchAll:
                _wyrmfireEngine.QuenchAllSlag();
                break;
            case WyrmfireCommandKind.TriggerFlare:
                _wyrmfireEngine.TryTriggerTuyereFlareBack(req.NodeId);
                break;
            case WyrmfireCommandKind.Reset:
                _wyrmfireEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralWyrmfireAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureWyrmfireVisualRoot()
    {
        if (_wyrmfireRoot == null)
        {
            _wyrmfireRoot = new Node3D { Name = "WyrmfireBellowsForgesRoot" };
            AddChild(_wyrmfireRoot);
        }

        _wyrmfirePlinthMesh ??= BuildCwWyrmfireHearthPlinthMesh(0.72f, 0.58f, 0.62f, 8);
        _wyrmfireBellowsMesh ??= BuildCwWyrmfireLeatherBellowsMesh(0.32f, 0.58f, 0.28f);
        _wyrmfireTuyereMesh ??= BuildCwWyrmfireTuyereNozzleMesh(0.14f, 0.09f, 0.48f, 8);
        _wyrmfireCrucibleMesh ??= BuildCwWyrmfireCrucibleMesh(0.28f, 0.34f, 0.48f, 10);
        _wyrmfireHaloMesh ??= BuildCwWyrmfireHaloMesh(0.64f, 0.84f, 0.08f, 14);

        _wyrmfireMatBasalt ??= MakeWyrmfireMaterial(new GColor(0.26f, 0.25f, 0.28f), 0.02f);
        _wyrmfireMatLeather ??= MakeWyrmfireMaterial(new GColor(0.48f, 0.27f, 0.16f), 0.0f);
        _wyrmfireMatIron ??= MakeWyrmfireMaterial(new GColor(0.34f, 0.36f, 0.40f), 0.04f);
        _wyrmfireMatCold ??= MakeWyrmfireMaterial(new GColor(0.36f, 0.38f, 0.44f), 0.05f);
        _wyrmfireMatCombusting ??= MakeWyrmfireMaterial(new GColor(0.95f, 0.42f, 0.12f), 0.85f);
        _wyrmfireMatSmelting ??= MakeWyrmfireMaterial(new GColor(0.98f, 0.72f, 0.28f), 1.25f);
        _wyrmfireMatReadyToTap ??= MakeWyrmfireMaterial(new GColor(0.55f, 0.88f, 1.0f), 1.45f);
        _wyrmfireMatQuenchSteam ??= MakeWyrmfireMaterial(new GColor(0.74f, 0.90f, 0.98f), 0.90f);
        _wyrmfireMatFlareBack ??= MakeWyrmfireMaterial(new GColor(1.0f, 0.22f, 0.10f), 1.85f);
    }

    private void EnsureWyrmfireForgeVisual(int idx)
    {
        if (_wyrmfireForgeRoots[idx] != null)
        {
            return;
        }

        var forgeRoot = new Node3D { Name = $"WyrmfireBellowsForge_{idx}" };
        _wyrmfireRoot!.AddChild(forgeRoot);

        var plinth = new MeshInstance3D
        {
            Name = "HearthStonePlinth",
            Mesh = _wyrmfirePlinthMesh,
            MaterialOverride = _wyrmfireMatBasalt
        };
        forgeRoot.AddChild(plinth);

        var leftBellows = new MeshInstance3D
        {
            Name = "LeftLeatherBellows",
            Mesh = _wyrmfireBellowsMesh,
            MaterialOverride = _wyrmfireMatLeather,
            Position = new GVector3(-0.38f, 0.42f, -0.52f)
        };
        forgeRoot.AddChild(leftBellows);

        var rightBellows = new MeshInstance3D
        {
            Name = "RightLeatherBellows",
            Mesh = _wyrmfireBellowsMesh,
            MaterialOverride = _wyrmfireMatLeather,
            Position = new GVector3(0.38f, 0.42f, -0.52f)
        };
        forgeRoot.AddChild(rightBellows);

        var tuyere = new MeshInstance3D
        {
            Name = "RunicTuyereNozzle",
            Mesh = _wyrmfireTuyereMesh,
            MaterialOverride = _wyrmfireMatIron,
            Position = new GVector3(0.0f, 0.52f, -0.18f)
        };
        forgeRoot.AddChild(tuyere);

        var crucible = new MeshInstance3D
        {
            Name = "MithrilCrucible",
            Mesh = _wyrmfireCrucibleMesh,
            MaterialOverride = _wyrmfireMatCold,
            Position = new GVector3(0.0f, 0.62f, 0.14f)
        };
        forgeRoot.AddChild(crucible);

        var halo = new MeshInstance3D
        {
            Name = "QuenchAndFlareHalo",
            Mesh = _wyrmfireHaloMesh,
            MaterialOverride = _wyrmfireMatQuenchSteam,
            Position = new GVector3(0.0f, 0.72f, 0.0f),
            Visible = false
        };
        forgeRoot.AddChild(halo);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 2.25f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 22,
            OutlineSize = 4,
            Modulate = new GColor(1.0f, 0.88f, 0.74f)
        };
        forgeRoot.AddChild(label);

        _wyrmfireForgeRoots[idx] = forgeRoot;
        _wyrmfirePlinthMeshes[idx] = plinth;
        _wyrmfireLeftBellowsMeshes[idx] = leftBellows;
        _wyrmfireRightBellowsMeshes[idx] = rightBellows;
        _wyrmfireTuyereMeshes[idx] = tuyere;
        _wyrmfireCrucibleMeshes[idx] = crucible;
        _wyrmfireHaloMeshes[idx] = halo;
        _wyrmfireForgeLabels[idx] = label;
        _lastRenderedWyrmfireStatus[idx] = (WyrmfireForgeStatus)255;
    }

    private StandardMaterial3D? SelectWyrmfireCrucibleMaterial(WyrmfireForgeStatus status) => status switch
    {
        WyrmfireForgeStatus.EmberCombusting or WyrmfireForgeStatus.Drafting => _wyrmfireMatCombusting,
        WyrmfireForgeStatus.CrucibleSmelting => _wyrmfireMatSmelting,
        WyrmfireForgeStatus.ReadyToTap => _wyrmfireMatReadyToTap,
        WyrmfireForgeStatus.SlagQuenching => _wyrmfireMatQuenchSteam,
        WyrmfireForgeStatus.TuyereFlareBack => _wyrmfireMatFlareBack,
        _ => _wyrmfireMatCold
    };

    private static StandardMaterial3D MakeWyrmfireMaterial(GColor albedo, float emissionEnergy) => new()
    {
        AlbedoColor = albedo,
        Metallic = 0.38f,
        Roughness = 0.42f,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        EmissionEnabled = emissionEnergy > 0.0f,
        Emission = albedo,
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static void AddWyrmfireCwTriangle(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 outwardNormal)
    {
        GVector3 n = outwardNormal.LengthSquared() > 1e-6f ? outwardNormal.Normalized() : GVector3.Up;
        st.SetNormal(n);
        if ((v1 - v0).Cross(v2 - v0).Dot(n) < 0.0f)
        {
            st.AddVertex(v0);
            st.AddVertex(v1);
            st.AddVertex(v2);
        }
        else
        {
            st.AddVertex(v0);
            st.AddVertex(v2);
            st.AddVertex(v1);
        }
    }

    private static void AddWyrmfireCwQuad(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 v3,
        GVector3 outwardNormal)
    {
        AddWyrmfireCwTriangle(st, v0, v1, v2, outwardNormal);
        AddWyrmfireCwTriangle(st, v0, v2, v3, outwardNormal);
    }

    private static ArrayMesh BuildCwWyrmfireHearthPlinthMesh(float baseRadius, float topRadius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var bottomCenter = GVector3.Zero;
        var topCenter = new GVector3(0.0f, height, 0.0f);

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var b0 = new GVector3(c0 * baseRadius, 0.0f, s0 * baseRadius);
            var b1 = new GVector3(c1 * baseRadius, 0.0f, s1 * baseRadius);
            var t0 = new GVector3(c0 * topRadius, height, s0 * topRadius);
            var t1 = new GVector3(c1 * topRadius, height, s1 * topRadius);

            GVector3 sideN = new GVector3(c0 + c1, 0.25f, s0 + s1).Normalized();
            AddWyrmfireCwQuad(st, b0, t0, t1, b1, sideN);
            AddWyrmfireCwTriangle(st, topCenter, t0, t1, GVector3.Up);
            AddWyrmfireCwTriangle(st, bottomCenter, b1, b0, GVector3.Down);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwWyrmfireLeatherBellowsMesh(float width, float length, float height)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hw = width * 0.5f;
        float frontW = hw * 0.35f;

        // Tapered bellows wedge extending along -Z (paddle back) to +Z (tuyere nozzle)
        var flb = new GVector3(-frontW, 0.0f, length * 0.5f);
        var frb = new GVector3(frontW, 0.0f, length * 0.5f);
        var flt = new GVector3(-frontW, height * 0.45f, length * 0.5f);
        var frt = new GVector3(frontW, height * 0.45f, length * 0.5f);

        var blb = new GVector3(-hw, 0.0f, -length * 0.5f);
        var brb = new GVector3(hw, 0.0f, -length * 0.5f);
        var blt = new GVector3(-hw, height, -length * 0.5f);
        var brt = new GVector3(hw, height, -length * 0.5f);

        AddWyrmfireCwQuad(st, blt, brt, frt, flt, GVector3.Up);
        AddWyrmfireCwQuad(st, blb, flb, frb, brb, GVector3.Down);
        AddWyrmfireCwQuad(st, blb, blt, flt, flb, GVector3.Left);
        AddWyrmfireCwQuad(st, frb, frt, brt, brb, GVector3.Right);
        AddWyrmfireCwQuad(st, blb, brb, brt, blt, GVector3.Forward);
        AddWyrmfireCwQuad(st, flb, flt, frt, frb, GVector3.Back);

        return st.Commit();
    }

    private static ArrayMesh BuildCwWyrmfireTuyereNozzleMesh(float backRadius, float frontRadius, float length, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hz = length * 0.5f;
        var backCenter = new GVector3(0.0f, 0.0f, -hz);
        var frontCenter = new GVector3(0.0f, 0.0f, hz);

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var b0 = new GVector3(c0 * backRadius, s0 * backRadius, -hz);
            var b1 = new GVector3(c1 * backRadius, s1 * backRadius, -hz);
            var f0 = new GVector3(c0 * frontRadius, s0 * frontRadius, hz);
            var f1 = new GVector3(c1 * frontRadius, s1 * frontRadius, hz);

            GVector3 sideN = new GVector3(c0 + c1, s0 + s1, 0.25f).Normalized();
            AddWyrmfireCwQuad(st, b0, f0, f1, b1, sideN);
            AddWyrmfireCwTriangle(st, frontCenter, f0, f1, GVector3.Back);
            AddWyrmfireCwTriangle(st, backCenter, b1, b0, GVector3.Forward);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwWyrmfireCrucibleMesh(float baseRadius, float rimRadius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float wall = 0.045f;
        var bottomCenter = GVector3.Zero;
        var innerFloorCenter = new GVector3(0.0f, wall, 0.0f);

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var ob0 = new GVector3(c0 * baseRadius, 0.0f, s0 * baseRadius);
            var ob1 = new GVector3(c1 * baseRadius, 0.0f, s1 * baseRadius);
            var ot0 = new GVector3(c0 * rimRadius, height, s0 * rimRadius);
            var ot1 = new GVector3(c1 * rimRadius, height, s1 * rimRadius);

            float inBase = MathF.Max(0.08f, baseRadius - wall);
            float inRim = MathF.Max(0.10f, rimRadius - wall);
            var ib0 = new GVector3(c0 * inBase, wall, s0 * inBase);
            var ib1 = new GVector3(c1 * inBase, wall, s1 * inBase);
            var it0 = new GVector3(c0 * inRim, height, s0 * inRim);
            var it1 = new GVector3(c1 * inRim, height, s1 * inRim);

            GVector3 outN = new GVector3(c0 + c1, 0.15f, s0 + s1).Normalized();
            GVector3 inN = new GVector3(-(c0 + c1), 0.15f, -(s0 + s1)).Normalized();

            AddWyrmfireCwQuad(st, ob0, ot0, ot1, ob1, outN);
            AddWyrmfireCwQuad(st, ib1, it1, it0, ib0, inN);
            AddWyrmfireCwQuad(st, it0, ot0, ot1, it1, GVector3.Up);
            AddWyrmfireCwTriangle(st, innerFloorCenter, ib0, ib1, GVector3.Up);
            AddWyrmfireCwTriangle(st, bottomCenter, ob1, ob0, GVector3.Down);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwWyrmfireHaloMesh(float innerRadius, float outerRadius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float hh = height * 0.5f;

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var ib0 = new GVector3(c0 * innerRadius, -hh, s0 * innerRadius);
            var ib1 = new GVector3(c1 * innerRadius, -hh, s1 * innerRadius);
            var it0 = new GVector3(c0 * innerRadius, hh, s0 * innerRadius);
            var it1 = new GVector3(c1 * innerRadius, hh, s1 * innerRadius);

            var ob0 = new GVector3(c0 * outerRadius, -hh, s0 * outerRadius);
            var ob1 = new GVector3(c1 * outerRadius, -hh, s1 * outerRadius);
            var ot0 = new GVector3(c0 * outerRadius, hh, s0 * outerRadius);
            var ot1 = new GVector3(c1 * outerRadius, hh, s1 * outerRadius);

            GVector3 outN = new GVector3(c0 + c1, 0.0f, s0 + s1).Normalized();
            GVector3 inN = -outN;

            AddWyrmfireCwQuad(st, ob0, ot0, ot1, ob1, outN);
            AddWyrmfireCwQuad(st, ib1, it1, it0, ib0, inN);
            AddWyrmfireCwQuad(st, it0, ot0, ot1, it1, GVector3.Up);
            AddWyrmfireCwQuad(st, ib0, ib1, ob1, ob0, GVector3.Down);
        }

        return st.Commit();
    }
}
