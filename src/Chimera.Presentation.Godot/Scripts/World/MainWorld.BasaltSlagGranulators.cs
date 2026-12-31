using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreGranulatorFrame = Chimera.Core.Physics.BasaltSlagGranulatorSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="BasaltSlagGranulatorEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> basalt quench-troughs, glowing molten slag sluice jets,
/// rotating verdigris bronze sieve drums, quenched volcanic-glass grit / mortar-sand hopper mounds,
/// and rising steam-plume boil-off columns using procedural bump-mapped <see cref="ShaderMaterial"/>s
/// (<c>cull_back</c>, <c>depth_draw_opaque</c>, <c>CastShadow = On</c>), displays per-mill
/// <see cref="Label3D"/> readouts, exposes an F3 summary line, and handles
/// <c>/slaggranulator [status|spawn|charge|jet|sieve|empty|flush|mode|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum BasaltGranulatorCommandKind : byte
    {
        Spawn = 0,
        LoadCharge = 1,
        SetQuenchJet = 2,
        SetSieveSpeed = 3,
        EmptyHopper = 4,
        FlushTrough = 5,
        SetMode = 6,
        Reset = 7
    }

    private readonly record struct BasaltGranulatorCommandRequest(
        BasaltGranulatorCommandKind Kind,
        uint GranulatorId,
        SVector3 Position,
        BasaltGranulatorMode Mode,
        SlagFeedKind FeedKind,
        float FloatA,
        float FloatB);

    private readonly object _basaltGranulatorLock = new();
    private BasaltSlagGranulatorEngine? _basaltGranulatorEngine;
    private readonly BasaltSlagGranulatorSnapshot _basaltGranulatorFallbackSnapshot = new();
    private readonly ConcurrentQueue<BasaltGranulatorCommandRequest> _pendingBasaltGranulatorRequests = new();
    private bool _basaltGranulatorInitialized;
    private uint _inspectedBasaltGranulatorId = 1u;

    private Node3D? _basaltGranulatorRoot;
    private ArrayMesh? _granulatorTroughFrameMesh;
    private ArrayMesh? _granulatorSlagJetMesh;
    private ArrayMesh? _granulatorBronzeSieveMesh;
    private ArrayMesh? _granulatorGritPileMesh;
    private ArrayMesh? _granulatorSteamPlumeMesh;

    private readonly ShaderMaterial?[] _granulatorTroughMaterials = new ShaderMaterial?[BasaltSlagGranulatorEngine.MaxGranulators];
    private readonly ShaderMaterial?[] _granulatorSlagJetMaterials = new ShaderMaterial?[BasaltSlagGranulatorEngine.MaxGranulators];
    private readonly ShaderMaterial?[] _granulatorSieveMaterials = new ShaderMaterial?[BasaltSlagGranulatorEngine.MaxGranulators];
    private readonly ShaderMaterial?[] _granulatorGritMaterials = new ShaderMaterial?[BasaltSlagGranulatorEngine.MaxGranulators];
    private readonly ShaderMaterial?[] _granulatorPlumeMaterials = new ShaderMaterial?[BasaltSlagGranulatorEngine.MaxSteamPlumes];

    private readonly Node3D?[] _granulatorNodeRoots = new Node3D?[BasaltSlagGranulatorEngine.MaxGranulators];
    private readonly MeshInstance3D?[] _granulatorTroughMeshes = new MeshInstance3D?[BasaltSlagGranulatorEngine.MaxGranulators];
    private readonly MeshInstance3D?[] _granulatorSlagJetMeshes = new MeshInstance3D?[BasaltSlagGranulatorEngine.MaxGranulators];
    private readonly MeshInstance3D?[] _granulatorSieveMeshes = new MeshInstance3D?[BasaltSlagGranulatorEngine.MaxGranulators];
    private readonly MeshInstance3D?[] _granulatorGritMeshes = new MeshInstance3D?[BasaltSlagGranulatorEngine.MaxGranulators];
    private readonly Label3D?[] _granulatorLabels = new Label3D?[BasaltSlagGranulatorEngine.MaxGranulators];
    private readonly MeshInstance3D?[] _granulatorPlumeMeshes = new MeshInstance3D?[BasaltSlagGranulatorEngine.MaxSteamPlumes];

    private ulong _lastGranulatorLabelRefreshTick = ulong.MaxValue;
    private uint _lastGranulatorInspectedRenderId = uint.MaxValue;

    public DoubleBufferedSnapshot<BasaltSlagGranulatorSnapshot>? BasaltSlagGranulatorSnapshotBuffer =>
        _basaltGranulatorEngine?.SnapshotBuffer;

    public BasaltSlagGranulatorSnapshot LatestBasaltSlagGranulatorSnapshot =>
        _basaltGranulatorEngine?.SnapshotBuffer.Current ?? _basaltGranulatorFallbackSnapshot;

    public void InitBasaltSlagGranulators()
    {
        SVector3 anchorBasaltMill = ResolveProceduralBasaltGranulatorAnchor(
            _shelterCenterPos.X - 11.5f,
            _shelterCenterPos.Z + 7.5f);
        SVector3 anchorPumiceSifter = ResolveProceduralBasaltGranulatorAnchor(
            _shelterCenterPos.X - 15.5f,
            _shelterCenterPos.Z + 4.0f);

        lock (_basaltGranulatorLock)
        {
            _basaltGranulatorEngine ??= new BasaltSlagGranulatorEngine();
            _basaltGranulatorEngine.Reset();
            _basaltGranulatorEngine.AttachFluxBus(_causalFluxBus);
            _basaltGranulatorEngine.AttachUnifiedField(_unifiedPotentialField);
            _basaltGranulatorEngine.AttachDfThermodynamics(
                _workOrderDfThermo,
                new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            uint idBasalt = _basaltGranulatorEngine.RegisterGranulator(
                anchorBasaltMill,
                facingYawRad: 0.42f,
                feedKind: SlagFeedKind.BasaltMagmaSlag,
                initialSlagChargeKg: 64.0f,
                initialSlagTempK: 1510.0f,
                quenchJetFlow01: 0.78f,
                sieveDrumSpeed01: 0.72f,
                mode: BasaltGranulatorMode.QuenchGranulating);

            _basaltGranulatorEngine.RegisterGranulator(
                anchorPumiceSifter,
                facingYawRad: 0.88f,
                feedKind: SlagFeedKind.PumiceFrothSlag,
                initialSlagChargeKg: 52.0f,
                initialSlagTempK: 1410.0f,
                quenchJetFlow01: 0.66f,
                sieveDrumSpeed01: 0.84f,
                mode: BasaltGranulatorMode.SiftingGrit);

            if (idBasalt != 0u) _inspectedBasaltGranulatorId = idBasalt;

            _basaltGranulatorEngine.Step(0UL, _voxelWorld, _unifiedPotentialField, _workOrderDfThermo, _causalFluxBus);
            _basaltGranulatorInitialized = true;
        }
    }

    public void StepBasaltSlagGranulatorsInWorker(ulong microTick)
    {
        if (!_basaltGranulatorInitialized)
        {
            InitBasaltSlagGranulators();
        }

        lock (_basaltGranulatorLock)
        {
            if (_basaltGranulatorEngine == null) return;

            while (_pendingBasaltGranulatorRequests.TryDequeue(out BasaltGranulatorCommandRequest req))
            {
                ApplyBasaltGranulatorCommandLocked(req);
            }

            _basaltGranulatorEngine.UpdateSimulation(
                microTick,
                BasaltSlagGranulatorEngine.FixedDeltaTime,
                _voxelWorld,
                _unifiedPotentialField,
                _workOrderDfThermo,
                _causalFluxBus);
        }
    }

    public void RenderBasaltSlagGranulators()
    {
        BasaltSlagGranulatorSnapshot snap = LatestBasaltSlagGranulatorSnapshot;
        if (!snap.Initialized) return;

        EnsureBasaltGranulatorVisualRoot();
        if (_basaltGranulatorRoot == null ||
            _granulatorTroughFrameMesh == null ||
            _granulatorSlagJetMesh == null ||
            _granulatorBronzeSieveMesh == null ||
            _granulatorGritPileMesh == null ||
            _granulatorSteamPlumeMesh == null)
        {
            return;
        }

        _basaltGranulatorRoot.Visible = !_isPaused && snap.GranulatorCount > 0;
        if (!_basaltGranulatorRoot.Visible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * BasaltSlagGranulatorEngine.FixedDeltaTime;
        bool refreshLabels = _lastGranulatorLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastGranulatorLabelRefreshTick >= 15UL ||
                             _lastGranulatorInspectedRenderId != _inspectedBasaltGranulatorId;
        if (refreshLabels)
        {
            _lastGranulatorLabelRefreshTick = tick;
            _lastGranulatorInspectedRenderId = _inspectedBasaltGranulatorId;
        }

        for (int i = 0; i < BasaltSlagGranulatorEngine.MaxGranulators; i++)
        {
            bool active = i < snap.GranulatorCount && snap.Granulators[i].IsActive != 0;
            if (!active)
            {
                if (_granulatorNodeRoots[i] != null) _granulatorNodeRoots[i]!.Visible = false;
                continue;
            }

            ref readonly BasaltSlagGranulatorNode gran = ref snap.Granulators[i];
            EnsureBasaltGranulatorVisual(i);

            Node3D root = _granulatorNodeRoots[i]!;
            MeshInstance3D slagJet = _granulatorSlagJetMeshes[i]!;
            MeshInstance3D sieveDrum = _granulatorSieveMeshes[i]!;
            MeshInstance3D gritPile = _granulatorGritMeshes[i]!;
            ShaderMaterial troughMat = _granulatorTroughMaterials[i]!;
            ShaderMaterial jetMat = _granulatorSlagJetMaterials[i]!;
            ShaderMaterial sieveMat = _granulatorSieveMaterials[i]!;
            ShaderMaterial gritMat = _granulatorGritMaterials[i]!;
            Label3D label = _granulatorLabels[i]!;

            root.Visible = true;
            root.GlobalPosition = new GVector3(gran.Position.X, gran.Position.Y, gran.Position.Z);
            root.Rotation = new GVector3(0.0f, gran.FacingYawRad, 0.0f);

            float troughHeat01 = Math.Clamp(
                (gran.QuenchWaterTempK - BasaltSlagGranulatorEngine.AmbientCavernTempK) / 85.0f,
                0.0f,
                1.0f);
            float jetFlow01 = Math.Clamp(gran.SlagSluiceJetFlowKgPerSec / 2.6f, 0.0f, 1.0f);

            troughMat.SetShaderParameter(ApparatusUniforms.Get("u_quench_jet01"), gran.QuenchJetFlow01);
            troughMat.SetShaderParameter(ApparatusUniforms.Get("u_shock01"), gran.ThermalShockRate01);
            troughMat.SetShaderParameter(ApparatusUniforms.Get("u_clog01"), gran.TroughSlagClog01);
            troughMat.SetShaderParameter(ApparatusUniforms.Get("u_water_heat01"), troughHeat01);
            troughMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (gran.GranulatorId * 0.35f));

            // Glowing molten basalt-slag sluice jet swells with flow rate
            slagJet.Visible = gran.SlagJetGlow01 > 0.04f && gran.SlagChargeMassKg > 0.02f;
            float jetWidth = 0.35f + (0.75f * jetFlow01);
            slagJet.Scale = new GVector3(jetWidth, 1.0f, jetWidth);
            jetMat.SetShaderParameter(ApparatusUniforms.Get("u_slag_glow01"), gran.SlagJetGlow01);
            jetMat.SetShaderParameter(ApparatusUniforms.Get("u_jet_flow01"), jetFlow01);
            jetMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (gran.GranulatorId * 0.5f));

            // Rotating bronze sieve drum spins continuously around its tilted Z axis
            sieveDrum.Position = new GVector3(0.0f, 0.96f, 0.45f);
            sieveDrum.Rotation = new GVector3(0.14f, 0.0f, gran.SieveDrumAngleRad);
            sieveMat.SetShaderParameter(ApparatusUniforms.Get("u_drum_speed01"), Math.Clamp(gran.SieveDrumAngularVelRadPerSec / BasaltSlagGranulatorEngine.MaxDrumAngularVelRadPerSec, 0.0f, 1.0f));
            sieveMat.SetShaderParameter(ApparatusUniforms.Get("u_shock01"), gran.ThermalShockRate01);
            sieveMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            // Volcanic-glass grit & mortar-sand hopper mound grows smoothly with fill level
            float gritFill01 = Math.Clamp(
                (gran.VolcanicGlassGritKg / BasaltSlagGranulatorEngine.MaxGritBinKg) * 0.55f + (gran.HopperFillFraction01 * 0.65f),
                0.08f,
                1.0f);
            gritPile.Visible = gran.VolcanicGlassGritKg > 0.05f || gran.MortarSandHopperKg > 0.05f;
            gritPile.Position = new GVector3(0.86f, 0.24f, 0.42f);
            gritPile.Scale = new GVector3(0.70f + 0.35f * gritFill01, 0.35f + 0.95f * gritFill01, 0.70f + 0.35f * gritFill01);
            gritMat.SetShaderParameter(ApparatusUniforms.Get("u_grit_fill01"), gritFill01);
            gritMat.SetShaderParameter(ApparatusUniforms.Get("u_pumice_mix01"), gran.FeedKind == SlagFeedKind.PumiceFrothSlag ? 0.85f : 0.32f);
            gritMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            if (refreshLabels)
            {
                string inspectTag = gran.GranulatorId == _inspectedBasaltGranulatorId ? " [INSPECTED]" : string.Empty;
                string feedTag = gran.HasMagmaSluiceFeed != 0 ? "MAGMA-SLUICE" : "BATCH-CHARGE";
                label.Position = new GVector3(0.0f, 3.65f, 0.0f);
                label.Text =
                    $"BASALT SLAG GRANULATOR #{gran.GranulatorId} [{gran.OperationalState} | {gran.Mode}]{inspectTag}\n" +
                    $"Slag={gran.FeedKind} {gran.SlagChargeMassKg:F1}kg @ {gran.SlagTempK:F0}K ({gran.SlagTempC:F0}C) | {feedTag} | Jet={gran.SlagSluiceJetFlowKgPerSec:F2}kg/s\n" +
                    $"Quench={gran.QuenchJetFlow01:P0} Water={gran.QuenchWaterMassKg:F1}kg ({gran.QuenchWaterTempC:F0}C) | Shock={gran.ThermalShockRate01:P0} | Clog={gran.TroughSlagClog01:P0}\n" +
                    $"Sieve={gran.SieveDrumAngularVelRadPerSec:F1}rad/s | GlassGrit={gran.VolcanicGlassGritKg:F1}kg (Tot {gran.TotalVolcanicGlassGritYieldKg:F1}kg) | Mortar={gran.MortarSandHopperKg:F1}kg (Dep {gran.TotalMortarSandDepositedKg:F1}kg) | Steam={gran.TotalSteamBoiledKg:F1}kg";
            }
        }

        for (int p = 0; p < BasaltSlagGranulatorEngine.MaxSteamPlumes; p++)
        {
            bool activePlume = p < snap.SteamPlumeCount && snap.SteamPlumes[p].IsActive != 0;
            if (!activePlume)
            {
                if (_granulatorPlumeMeshes[p] != null) _granulatorPlumeMeshes[p]!.Visible = false;
                continue;
            }

            ref readonly BasaltSteamPlumeNode plume = ref snap.SteamPlumes[p];
            EnsureBasaltSteamPlumeVisual(p);

            MeshInstance3D plumeMesh = _granulatorPlumeMeshes[p]!;
            ShaderMaterial plumeMat = _granulatorPlumeMaterials[p]!;
            plumeMesh.Visible = true;

            float height = MathF.Max(0.45f, plume.PlumeApex.Y - plume.Origin.Y);
            float radius = MathF.Max(0.24f, plume.RadiusMeters);
            plumeMesh.GlobalPosition = new GVector3(plume.Origin.X, plume.Origin.Y, plume.Origin.Z);
            plumeMesh.Scale = new GVector3(radius, height, radius);

            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_steam01"), plume.SteamDensity01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_pumice_dust01"), plume.PumiceDustDensity01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (p * 0.55f));
        }
    }

    public string BuildBasaltSlagGranulatorsDebugLine()
    {
        BasaltSlagGranulatorSnapshot snap = LatestBasaltSlagGranulatorSnapshot;
        if (!snap.Initialized) return "Basalt Slag Granulators: Dormant";
        CoreGranulatorFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Basalt Slag Granulators: {f.ActiveGranulatorCount} (Quench:{f.QuenchingCount} Sifting:{f.SiftingCount} SteamSurges:{f.SteamSurgeCount}) | " +
            $"MeanSlag={f.MeanSlagTempK:F0}K | Water={f.MeanQuenchWaterTempK:F0}K | GlassGrit={f.TotalVolcanicGlassGritKg:F1}kg | " +
            $"MortarSand={f.TotalMortarSandDepositedKg:F1}kg | Steam={f.TotalSteamBoiledKg:F1}kg [/slaggranulator]");
    }

    public bool TryHandleBasaltSlagGranulatorCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#7fd4c8]{BuildBasaltSlagGranulatorsDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralBasaltGranulatorAnchor(_cameraController.HeroPosition.X - 3.5f, _cameraController.HeroPosition.Z + 3.5f)
                    : ResolveProceduralBasaltGranulatorAnchor(_shelterCenterPos.X - 11.5f, _shelterCenterPos.Z + 7.5f);
                SlagFeedKind feed = parts.Length >= 3 ? ParseSlagFeedKind(parts[2]) : SlagFeedKind.BasaltMagmaSlag;
                float quenchJet = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedJet)
                    ? parsedJet
                    : 0.78f;
                _pendingBasaltGranulatorRequests.Enqueue(new BasaltGranulatorCommandRequest(
                    BasaltGranulatorCommandKind.Spawn, 0u, p, BasaltGranulatorMode.QuenchGranulating, feed, quenchJet, 0.72f));
                _commandChat?.AddLogMessage($"[color=#7fd4c8]Queued basalt slag granulator erection ({feed}, quenchJet={quenchJet:P0}).[/color]");
                return true;
            }

            case "charge":
            {
                uint gid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltGranulatorId;
                SlagFeedKind feed = parts.Length >= 4 ? ParseSlagFeedKind(parts[3]) : SlagFeedKind.BasaltMagmaSlag;
                float massKg = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedMass)
                    ? parsedMass
                    : 36.0f;
                float tempK = parts.Length >= 6 && float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedTemp)
                    ? parsedTemp
                    : 1500.0f;
                _pendingBasaltGranulatorRequests.Enqueue(new BasaltGranulatorCommandRequest(
                    BasaltGranulatorCommandKind.LoadCharge, gid, SVector3.Zero, BasaltGranulatorMode.QuenchGranulating, feed, massKg, tempK));
                _commandChat?.AddLogMessage($"[color=#ffaa55]Queued molten {feed} charge ({massKg:F1}kg @ {tempK:F0}K) on granulator #{gid}.[/color]");
                return true;
            }

            case "jet":
            {
                uint gid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltGranulatorId;
                float flow01 = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFlow)
                    ? parsedFlow
                    : 0.85f;
                _pendingBasaltGranulatorRequests.Enqueue(new BasaltGranulatorCommandRequest(
                    BasaltGranulatorCommandKind.SetQuenchJet, gid, SVector3.Zero, BasaltGranulatorMode.QuenchGranulating, SlagFeedKind.None, flow01, 0.0f));
                _commandChat?.AddLogMessage($"[color=#8fd6ff]Queued quench-trough jet flow ({flow01:P0}) on granulator #{gid}.[/color]");
                return true;
            }

            case "sieve":
            {
                uint gid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltGranulatorId;
                float speed01 = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedSpeed)
                    ? parsedSpeed
                    : 0.90f;
                _pendingBasaltGranulatorRequests.Enqueue(new BasaltGranulatorCommandRequest(
                    BasaltGranulatorCommandKind.SetSieveSpeed, gid, SVector3.Zero, BasaltGranulatorMode.SiftingGrit, SlagFeedKind.None, speed01, 0.0f));
                _commandChat?.AddLogMessage($"[color=#7fd4c8]Queued bronze sieve drum speed ({speed01:P0}) on granulator #{gid}.[/color]");
                return true;
            }

            case "empty":
            {
                uint gid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltGranulatorId;
                _pendingBasaltGranulatorRequests.Enqueue(new BasaltGranulatorCommandRequest(
                    BasaltGranulatorCommandKind.EmptyHopper, gid, SVector3.Zero, BasaltGranulatorMode.HopperDumping, SlagFeedKind.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#e8d29e]Queued mortar-sand hopper deposit on granulator #{gid}.[/color]");
                return true;
            }

            case "flush":
            {
                uint gid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltGranulatorId;
                _pendingBasaltGranulatorRequests.Enqueue(new BasaltGranulatorCommandRequest(
                    BasaltGranulatorCommandKind.FlushTrough, gid, SVector3.Zero, BasaltGranulatorMode.TroughFlushing, SlagFeedKind.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#8fd6ff]Queued quench-trough clinker flush on granulator #{gid}.[/color]");
                return true;
            }

            case "mode":
            {
                uint gid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltGranulatorId;
                BasaltGranulatorMode mode = parts.Length >= 4 ? ParseGranulatorMode(parts[3]) : BasaltGranulatorMode.QuenchGranulating;
                _pendingBasaltGranulatorRequests.Enqueue(new BasaltGranulatorCommandRequest(
                    BasaltGranulatorCommandKind.SetMode, gid, SVector3.Zero, mode, SlagFeedKind.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#7fd4c8]Queued mode {mode} on granulator #{gid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltGranulatorId;
                _inspectedBasaltGranulatorId = targetId;
                BasaltSlagGranulatorSnapshot snap = LatestBasaltSlagGranulatorSnapshot;
                if (TryFindGranulatorInSnapshot(snap, targetId, out BasaltSlagGranulatorNode gran))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#7fd4c8]Basalt Granulator #{gran.GranulatorId} [{gran.OperationalState} | {gran.Mode}] " +
                        $"Slag={gran.FeedKind} {gran.SlagChargeMassKg:F1}kg @ {gran.SlagTempK:F0}K ({gran.SlagTempC:F0}C) | " +
                        $"Jet={gran.SlagSluiceJetFlowKgPerSec:F2}kg/s | Quench={gran.QuenchJetFlow01:P0} ({gran.QuenchWaterMassKg:F1}kg @ {gran.QuenchWaterTempC:F0}C) | " +
                        $"Shock={gran.ThermalShockRate01:P0} | Sieve={gran.SieveDrumAngularVelRadPerSec:F1}rad/s | " +
                        $"GlassGrit={gran.VolcanicGlassGritKg:F1}kg (Tot {gran.TotalVolcanicGlassGritYieldKg:F1}kg) | " +
                        $"Mortar={gran.MortarSandHopperKg:F1}kg (Dep {gran.TotalMortarSandDepositedKg:F1}kg) | Steam={gran.TotalSteamBoiledKg:F1}kg[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Basalt slag granulator #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingBasaltGranulatorRequests.Enqueue(new BasaltGranulatorCommandRequest(
                    BasaltGranulatorCommandKind.Reset, 0u, SVector3.Zero, BasaltGranulatorMode.Dormant, SlagFeedKind.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued basalt slag granulators reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /slaggranulator [status|spawn [basalt|pumice|obsidian|iron] [jet01]|charge [id] [basalt|pumice|obsidian|iron] [massKg] [tempK]|jet [id] [flow01]|sieve [id] [speed01]|empty [id]|flush [id]|mode [id] [sluice|quench|sift|dump|flush|dormant]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindGranulatorInSnapshot(
        BasaltSlagGranulatorSnapshot snap,
        uint granulatorId,
        out BasaltSlagGranulatorNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.GranulatorCount, snap.Granulators.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Granulators[i].IsActive != 0 && snap.Granulators[i].GranulatorId == granulatorId)
                {
                    found = snap.Granulators[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyBasaltGranulatorCommandLocked(BasaltGranulatorCommandRequest req)
    {
        if (_basaltGranulatorEngine == null) return;
        switch (req.Kind)
        {
            case BasaltGranulatorCommandKind.Spawn:
            {
                uint id = _basaltGranulatorEngine.RegisterGranulator(
                    req.Position,
                    facingYawRad: 0.42f,
                    feedKind: req.FeedKind,
                    initialSlagChargeKg: 54.0f,
                    initialSlagTempK: 1490.0f,
                    quenchJetFlow01: req.FloatA,
                    sieveDrumSpeed01: req.FloatB,
                    mode: req.Mode);
                if (id != 0u) _inspectedBasaltGranulatorId = id;
                break;
            }
            case BasaltGranulatorCommandKind.LoadCharge:
                _basaltGranulatorEngine.LoadMoltenSlagCharge(req.GranulatorId, req.FeedKind, req.FloatA, req.FloatB);
                break;
            case BasaltGranulatorCommandKind.SetQuenchJet:
                _basaltGranulatorEngine.SetQuenchJetFlow(req.GranulatorId, req.FloatA);
                break;
            case BasaltGranulatorCommandKind.SetSieveSpeed:
                _basaltGranulatorEngine.SetSieveDrumSpeed(req.GranulatorId, req.FloatA);
                break;
            case BasaltGranulatorCommandKind.EmptyHopper:
                _basaltGranulatorEngine.EmptyMortarHopper(req.GranulatorId, depositToVoxelWorld: true);
                break;
            case BasaltGranulatorCommandKind.FlushTrough:
                _basaltGranulatorEngine.FlushQuenchTrough(req.GranulatorId);
                break;
            case BasaltGranulatorCommandKind.SetMode:
                _basaltGranulatorEngine.SetGranulatorMode(req.GranulatorId, req.Mode);
                break;
            case BasaltGranulatorCommandKind.Reset:
                _basaltGranulatorEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralBasaltGranulatorAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private static SlagFeedKind ParseSlagFeedKind(string token) => token.ToLowerInvariant() switch
    {
        "pumice" or "froth" => SlagFeedKind.PumiceFrothSlag,
        "obsidian" or "frit" => SlagFeedKind.ObsidianFritSlag,
        "iron" or "bloom" => SlagFeedKind.IronBloomSlag,
        "none" or "empty" => SlagFeedKind.None,
        _ => SlagFeedKind.BasaltMagmaSlag
    };

    private static BasaltGranulatorMode ParseGranulatorMode(string token) => token.ToLowerInvariant() switch
    {
        "sluice" => BasaltGranulatorMode.SlagSluicing,
        "sift" or "sifting" => BasaltGranulatorMode.SiftingGrit,
        "dump" or "empty" => BasaltGranulatorMode.HopperDumping,
        "flush" => BasaltGranulatorMode.TroughFlushing,
        "dormant" or "off" => BasaltGranulatorMode.Dormant,
        _ => BasaltGranulatorMode.QuenchGranulating
    };
}
