using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreAlembicFrame = Chimera.Core.Physics.AmberFumeAlembicSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="AmberFumeAlembicEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> hearth-stone bases, glowing amber-glass retorts, coiled copper
/// serpentine vapor condensers, lifting pressure-seal caps, aromatic spore-tincture drip phials, and
/// rising buoyant vapor plumes using procedural bump-mapped <see cref="ShaderMaterial"/>s
/// (<c>cull_back</c>, <c>depth_draw_opaque</c>, <c>CastShadow = On</c>), displays per-alembic
/// <see cref="Label3D"/> readouts, exposes an F3 summary line, and handles
/// <c>/alembic [status|spawn|resin|coil|vent|collect|scour|mode|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum AmberAlembicCommandKind : byte
    {
        Spawn = 0,
        LoadResin = 1,
        SetCoilFlow = 2,
        VentSeal = 3,
        CollectPhials = 4,
        ScourCoil = 5,
        SetMode = 6,
        Reset = 7
    }

    private readonly record struct AmberAlembicCommandRequest(
        AmberAlembicCommandKind Kind,
        uint AlembicId,
        SVector3 Position,
        AmberAlembicMode Mode,
        AmberResinChargeKind ResinKind,
        float FloatA,
        float FloatB);

    private readonly object _amberAlembicLock = new();
    private AmberFumeAlembicEngine? _amberAlembicEngine;
    private readonly AmberFumeAlembicSnapshot _amberAlembicFallbackSnapshot = new();
    private readonly ConcurrentQueue<AmberAlembicCommandRequest> _pendingAmberAlembicRequests = new();
    private bool _amberAlembicInitialized;
    private uint _inspectedAmberAlembicId = 1u;

    private Node3D? _amberAlembicRoot;
    private ArrayMesh? _amberHearthPlinthMesh;
    private ArrayMesh? _amberGlassRetortMesh;
    private ArrayMesh? _amberCopperCoilMesh;
    private ArrayMesh? _amberPressureSealMesh;
    private ArrayMesh? _amberPhialMesh;
    private ArrayMesh? _amberVaporPlumeMesh;

    private readonly ShaderMaterial?[] _amberHearthMaterials = new ShaderMaterial?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly ShaderMaterial?[] _amberRetortMaterials = new ShaderMaterial?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly ShaderMaterial?[] _amberCoilMaterials = new ShaderMaterial?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly ShaderMaterial?[] _amberSealMaterials = new ShaderMaterial?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly ShaderMaterial?[] _amberPhialMaterials = new ShaderMaterial?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly ShaderMaterial?[] _amberPlumeMaterials = new ShaderMaterial?[AmberFumeAlembicEngine.MaxVaporPlumes];

    private readonly Node3D?[] _amberAlembicRoots = new Node3D?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly MeshInstance3D?[] _amberHearthMeshes = new MeshInstance3D?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly MeshInstance3D?[] _amberRetortMeshes = new MeshInstance3D?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly MeshInstance3D?[] _amberCoilMeshes = new MeshInstance3D?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly MeshInstance3D?[] _amberSealMeshes = new MeshInstance3D?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly MeshInstance3D?[,] _amberPhialMeshes = new MeshInstance3D?[AmberFumeAlembicEngine.MaxAlembics, 3];
    private readonly Label3D?[] _amberAlembicLabels = new Label3D?[AmberFumeAlembicEngine.MaxAlembics];
    private readonly MeshInstance3D?[] _amberPlumeMeshes = new MeshInstance3D?[AmberFumeAlembicEngine.MaxVaporPlumes];

    private ulong _lastAmberLabelRefreshTick = ulong.MaxValue;
    private uint _lastAmberInspectedRenderId = uint.MaxValue;

    public DoubleBufferedSnapshot<AmberFumeAlembicSnapshot>? AmberFumeAlembicSnapshotBuffer =>
        _amberAlembicEngine?.SnapshotBuffer;

    public AmberFumeAlembicSnapshot LatestAmberFumeAlembicSnapshot =>
        _amberAlembicEngine?.SnapshotBuffer.Current ?? _amberAlembicFallbackSnapshot;

    public void InitAmberFumeAlembics()
    {
        SVector3 anchorAmberStill = ResolveProceduralAmberAlembicAnchor(
            _shelterCenterPos.X + 8.5f,
            _shelterCenterPos.Z + 10.5f);
        SVector3 anchorSporeCondenser = ResolveProceduralAmberAlembicAnchor(
            _shelterCenterPos.X + 12.5f,
            _shelterCenterPos.Z + 11.5f);

        lock (_amberAlembicLock)
        {
            _amberAlembicEngine ??= new AmberFumeAlembicEngine();
            _amberAlembicEngine.Reset();
            _amberAlembicEngine.AttachFluxBus(_causalFluxBus);
            _amberAlembicEngine.AttachUnifiedField(_unifiedPotentialField);
            _amberAlembicEngine.AttachDfThermodynamics(
                _workOrderDfThermo,
                new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            uint idStill = _amberAlembicEngine.RegisterAlembic(
                anchorAmberStill,
                facingYawRad: -0.35f,
                condenserCoilFlow01: 0.78f,
                resinKind: AmberResinChargeKind.GlowCapSporeResin,
                initialRetortTempK: 458.0f,
                initialResinKg: 20.0f,
                initialSporeHerbKg: 7.5f,
                mode: AmberAlembicMode.SerpentineCondensing);

            _amberAlembicEngine.RegisterAlembic(
                anchorSporeCondenser,
                facingYawRad: -0.75f,
                condenserCoilFlow01: 0.64f,
                resinKind: AmberResinChargeKind.RunicGoldleafBalm,
                initialRetortTempK: 482.0f,
                initialResinKg: 16.0f,
                initialSporeHerbKg: 9.0f,
                mode: AmberAlembicMode.SporeSteeping);

            if (idStill != 0u) _inspectedAmberAlembicId = idStill;

            _amberAlembicEngine.Step(0UL, _voxelWorld, _unifiedPotentialField, _workOrderDfThermo, _causalFluxBus);
            _amberAlembicInitialized = true;
        }
    }

    public void StepAmberFumeAlembicsInWorker(ulong microTick)
    {
        if (!_amberAlembicInitialized)
        {
            InitAmberFumeAlembics();
        }

        lock (_amberAlembicLock)
        {
            if (_amberAlembicEngine == null) return;

            while (_pendingAmberAlembicRequests.TryDequeue(out AmberAlembicCommandRequest req))
            {
                ApplyAmberAlembicCommandLocked(req);
            }

            _amberAlembicEngine.UpdateSimulation(
                microTick,
                AmberFumeAlembicEngine.FixedDeltaTime,
                _voxelWorld,
                _unifiedPotentialField,
                _workOrderDfThermo,
                _causalFluxBus);
        }
    }

    public void RenderAmberFumeAlembics()
    {
        AmberFumeAlembicSnapshot snap = LatestAmberFumeAlembicSnapshot;
        if (!snap.Initialized) return;

        EnsureAmberAlembicVisualRoot();
        if (_amberAlembicRoot == null ||
            _amberHearthPlinthMesh == null ||
            _amberGlassRetortMesh == null ||
            _amberCopperCoilMesh == null ||
            _amberPressureSealMesh == null ||
            _amberPhialMesh == null ||
            _amberVaporPlumeMesh == null)
        {
            return;
        }

        _amberAlembicRoot.Visible = !_isPaused && snap.AlembicCount > 0;
        if (!_amberAlembicRoot.Visible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * AmberFumeAlembicEngine.FixedDeltaTime;
        bool refreshLabels = _lastAmberLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastAmberLabelRefreshTick >= 15UL ||
                             _lastAmberInspectedRenderId != _inspectedAmberAlembicId;
        if (refreshLabels)
        {
            _lastAmberLabelRefreshTick = tick;
            _lastAmberInspectedRenderId = _inspectedAmberAlembicId;
        }

        for (int i = 0; i < AmberFumeAlembicEngine.MaxAlembics; i++)
        {
            bool active = i < snap.AlembicCount && snap.Alembics[i].IsActive != 0;
            if (!active)
            {
                if (_amberAlembicRoots[i] != null) _amberAlembicRoots[i]!.Visible = false;
                continue;
            }

            ref readonly AmberFumeAlembicNode alembic = ref snap.Alembics[i];
            EnsureAmberAlembicVisual(i);

            Node3D root = _amberAlembicRoots[i]!;
            MeshInstance3D sealCap = _amberSealMeshes[i]!;
            ShaderMaterial hearthMat = _amberHearthMaterials[i]!;
            ShaderMaterial retortMat = _amberRetortMaterials[i]!;
            ShaderMaterial coilMat = _amberCoilMaterials[i]!;
            ShaderMaterial sealMat = _amberSealMaterials[i]!;
            ShaderMaterial phialMat = _amberPhialMaterials[i]!;
            Label3D label = _amberAlembicLabels[i]!;

            root.Visible = true;
            root.GlobalPosition = new GVector3(alembic.Position.X, alembic.Position.Y, alembic.Position.Z);
            root.Rotation = new GVector3(0.0f, alembic.FacingYawRad, 0.0f);

            float retortHeat01 = Math.Clamp(
                (alembic.RetortTempK - AmberFumeAlembicEngine.AmbientCavernTempK) / 280.0f,
                0.0f,
                1.0f);
            float coilHeat01 = Math.Clamp(
                (alembic.CoilTempK - AmberFumeAlembicEngine.AmbientCavernTempK) / 140.0f,
                0.0f,
                1.0f);
            float pressure01 = Math.Clamp(
                (alembic.VaporHeadPressureKPa - AmberFumeAlembicEngine.AtmosphericPressureKPa) / 210.0f,
                0.0f,
                1.0f);

            hearthMat.SetShaderParameter(ApparatusUniforms.Get("u_hearth_heat01"), retortHeat01);
            hearthMat.SetShaderParameter(ApparatusUniforms.Get("u_relief01"), alembic.HearthOverheatRelief01);
            hearthMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (alembic.AlembicId * 0.35f));

            retortMat.SetShaderParameter(ApparatusUniforms.Get("u_boil01"), alembic.ResinBoilFraction01);
            retortMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), retortHeat01);
            retortMat.SetShaderParameter(ApparatusUniforms.Get("u_resin_fill01"), Math.Clamp(alembic.AmberResinChargeKg / 24.0f, 0.08f, 1.0f));
            retortMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (alembic.AlembicId * 0.5f));

            coilMat.SetShaderParameter(ApparatusUniforms.Get("u_verdigris01"), alembic.CoilVerdigris01);
            coilMat.SetShaderParameter(ApparatusUniforms.Get("u_coil_flow01"), alembic.CondenserCoilFlow01);
            coilMat.SetShaderParameter(ApparatusUniforms.Get("u_coil_heat01"), coilHeat01);
            coilMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            // Weighted pressure seal cap lifts & tilts open when vapor pressure pops or vents
            float liftY = 1.98f + (0.24f * alembic.PressureSealLift01);
            sealCap.Position = new GVector3(0.0f, liftY, 0.0f);
            sealCap.Rotation = new GVector3(alembic.PressureSealLift01 * 0.28f, 0.0f, 0.0f);
            sealMat.SetShaderParameter(ApparatusUniforms.Get("u_seal_lift01"), alembic.PressureSealLift01);
            sealMat.SetShaderParameter(ApparatusUniforms.Get("u_pressure01"), pressure01);

            phialMat.SetShaderParameter(ApparatusUniforms.Get("u_fill01"), alembic.PhialFillFraction01);
            phialMat.SetShaderParameter(ApparatusUniforms.Get("u_potency01"), alembic.TincturePotency01);
            phialMat.SetShaderParameter(ApparatusUniforms.Get("u_drip01"), alembic.IsCondensingTincture ? 1.0f : 0.0f);
            phialMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            int visiblePhials = Math.Clamp(1 + Math.Min(2, alembic.FilledTincturePhials), 1, 3);
            for (int p = 0; p < 3; p++)
            {
                MeshInstance3D phial = _amberPhialMeshes[i, p]!;
                phial.Visible = p < visiblePhials;
            }

            if (refreshLabels)
            {
                string inspectTag = alembic.AlembicId == _inspectedAmberAlembicId ? " [INSPECTED]" : string.Empty;
                string hearthTag = alembic.HasHearthHeatBelow != 0 ? "HEARTH-FIRED" : "SIMMER-BASE";
                string sporeTag = alembic.HasSporeFloraNearby != 0 ? " +SPORE-FLORA" : string.Empty;
                label.Position = new GVector3(0.0f, 3.25f, 0.0f);
                label.Text =
                    $"AMBER FUME ALEMBIC #{alembic.AlembicId} [{alembic.OperationalState} | {alembic.Mode}]{inspectTag}\n" +
                    $"Retort={alembic.RetortTempK:F0}K ({alembic.RetortTempC:F0}C) | {hearthTag}{sporeTag} | Seal={alembic.VaporHeadPressureKPa:F0}kPa (Lift={alembic.PressureSealLift01:P0})\n" +
                    $"CoilFlow={alembic.CondenserCoilFlow01:P0} (Coil={alembic.CoilTempK:F0}K, Verdigris={alembic.CoilVerdigris01:P0}) | Relief={alembic.HearthOverheatRelief01:P0}\n" +
                    $"Resin={alembic.ResinKind} ({alembic.AmberResinChargeKg:F1}kg) | Tincture={alembic.DripRateMlPerSec:F1}mL/s ({alembic.CollectedTinctureMl:F0}mL, {alembic.FilledTincturePhials} phials, Pot={alembic.TincturePotency01:P0})";
            }
        }

        for (int p = 0; p < AmberFumeAlembicEngine.MaxVaporPlumes; p++)
        {
            bool activePlume = p < snap.VaporPlumeCount && snap.VaporPlumes[p].IsActive != 0;
            if (!activePlume)
            {
                if (_amberPlumeMeshes[p] != null) _amberPlumeMeshes[p]!.Visible = false;
                continue;
            }

            ref readonly AmberVaporPlumeNode plume = ref snap.VaporPlumes[p];
            EnsureAmberPlumeVisual(p);

            MeshInstance3D plumeMesh = _amberPlumeMeshes[p]!;
            ShaderMaterial plumeMat = _amberPlumeMaterials[p]!;
            plumeMesh.Visible = true;

            float height = MathF.Max(0.45f, plume.PlumeApex.Y - plume.Origin.Y);
            float radius = MathF.Max(0.20f, plume.RadiusMeters);
            plumeMesh.GlobalPosition = new GVector3(plume.Origin.X, plume.Origin.Y, plume.Origin.Z);
            plumeMesh.Scale = new GVector3(radius, height, radius);

            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_fume01"), plume.AmberFumeDensity01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_spore01"), plume.SporeAroma01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_relief01"), plume.IsReliefVenting != 0 ? 1.0f : 0.0f);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (p * 0.55f));
        }
    }

    public string BuildAmberFumeAlembicsDebugLine()
    {
        AmberFumeAlembicSnapshot snap = LatestAmberFumeAlembicSnapshot;
        if (!snap.Initialized) return "Amber Fume Alembics: Dormant";
        CoreAlembicFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Amber Fume Alembics: {f.ActiveAlembicCount} (Boiling:{f.BoilingAlembicCount} Condensing:{f.CondensingAlembicCount} Relief:{f.ReliefVentingCount}) | " +
            $"MeanRetort={f.MeanRetortTempK:F0}K | Peak={f.PeakRetortTempK:F0}K | Seal={f.MeanVaporPressureKPa:F0}kPa | " +
            $"Tincture={f.TotalCollectedTinctureMl:F0}mL ({f.TotalFilledPhials} phials) | Vented={f.TotalVentedVaporKg:F2}kg [/alembic]");
    }

    public bool TryHandleAmberFumeAlembicCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#ffcf6e]{BuildAmberFumeAlembicsDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralAmberAlembicAnchor(_cameraController.HeroPosition.X + 3.2f, _cameraController.HeroPosition.Z + 3.2f)
                    : ResolveProceduralAmberAlembicAnchor(_shelterCenterPos.X + 9.0f, _shelterCenterPos.Z + 10.5f);
                AmberResinChargeKind resin = parts.Length >= 3 ? ParseAmberResinKind(parts[2]) : AmberResinChargeKind.GlowCapSporeResin;
                float flow = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFlow)
                    ? parsedFlow
                    : 0.76f;
                _pendingAmberAlembicRequests.Enqueue(new AmberAlembicCommandRequest(
                    AmberAlembicCommandKind.Spawn, 0u, p, AmberAlembicMode.SerpentineCondensing, resin, flow, 455.0f));
                _commandChat?.AddLogMessage($"[color=#ffcf6e]Queued amber fume alembic assembly ({resin}, coilFlow={flow:P0}).[/color]");
                return true;
            }

            case "resin":
            {
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAmberAlembicId;
                AmberResinChargeKind resin = parts.Length >= 4 ? ParseAmberResinKind(parts[3]) : AmberResinChargeKind.GlowCapSporeResin;
                float resinKg = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedResin)
                    ? parsedResin
                    : 14.0f;
                float sporeKg = parts.Length >= 6 && float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedSpore)
                    ? parsedSpore
                    : 5.0f;
                _pendingAmberAlembicRequests.Enqueue(new AmberAlembicCommandRequest(
                    AmberAlembicCommandKind.LoadResin, aid, SVector3.Zero, AmberAlembicMode.SerpentineCondensing, resin, resinKg, sporeKg));
                _commandChat?.AddLogMessage($"[color=#ffcf6e]Queued amber resin charge {resin} ({resinKg:F1}kg, +{sporeKg:F1}kg spore herbs) on alembic #{aid}.[/color]");
                return true;
            }

            case "coil":
            {
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAmberAlembicId;
                float flow01 = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFlow)
                    ? parsedFlow
                    : 0.85f;
                _pendingAmberAlembicRequests.Enqueue(new AmberAlembicCommandRequest(
                    AmberAlembicCommandKind.SetCoilFlow, aid, SVector3.Zero, AmberAlembicMode.SerpentineCondensing, AmberResinChargeKind.None, flow01, 0.0f));
                _commandChat?.AddLogMessage($"[color=#7ee2c4]Queued copper serpentine coil coolant flow ({flow01:P0}) on alembic #{aid}.[/color]");
                return true;
            }

            case "vent":
            {
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAmberAlembicId;
                float lift01 = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedLift)
                    ? parsedLift
                    : 1.0f;
                _pendingAmberAlembicRequests.Enqueue(new AmberAlembicCommandRequest(
                    AmberAlembicCommandKind.VentSeal, aid, SVector3.Zero, AmberAlembicMode.SealPurging, AmberResinChargeKind.None, lift01, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffcf6e]Queued alembic pressure-seal vent ({lift01:P0}) on alembic #{aid}.[/color]");
                return true;
            }

            case "collect":
            {
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAmberAlembicId;
                _pendingAmberAlembicRequests.Enqueue(new AmberAlembicCommandRequest(
                    AmberAlembicCommandKind.CollectPhials, aid, SVector3.Zero, AmberAlembicMode.SerpentineCondensing, AmberResinChargeKind.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#b8f28c]Queued spore-tincture phial collection from alembic #{aid}.[/color]");
                return true;
            }

            case "scour":
            {
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAmberAlembicId;
                _pendingAmberAlembicRequests.Enqueue(new AmberAlembicCommandRequest(
                    AmberAlembicCommandKind.ScourCoil, aid, SVector3.Zero, AmberAlembicMode.SerpentineCondensing, AmberResinChargeKind.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#7ee2c4]Queued copper serpentine verdigris scour on alembic #{aid}.[/color]");
                return true;
            }

            case "mode":
            {
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAmberAlembicId;
                AmberAlembicMode mode = parts.Length >= 4 ? ParseAmberAlembicMode(parts[3]) : AmberAlembicMode.SerpentineCondensing;
                _pendingAmberAlembicRequests.Enqueue(new AmberAlembicCommandRequest(
                    AmberAlembicCommandKind.SetMode, aid, SVector3.Zero, mode, AmberResinChargeKind.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffcf6e]Queued alembic mode {mode} on alembic #{aid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedAmberAlembicId;
                _inspectedAmberAlembicId = targetId;
                AmberFumeAlembicSnapshot snap = LatestAmberFumeAlembicSnapshot;
                if (TryFindAmberAlembicInSnapshot(snap, targetId, out AmberFumeAlembicNode alembic))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#ffcf6e]Amber Alembic #{alembic.AlembicId} [{alembic.OperationalState} | {alembic.Mode}] " +
                        $"Retort={alembic.RetortTempK:F0}K ({alembic.RetortTempC:F0}C) | Seal={alembic.VaporHeadPressureKPa:F0}kPa (Lift={alembic.PressureSealLift01:P0}) | " +
                        $"Coil={alembic.CoilTempK:F0}K (Flow={alembic.CondenserCoilFlow01:P0}, Verdigris={alembic.CoilVerdigris01:P0}) | " +
                        $"Resin={alembic.ResinKind} {alembic.AmberResinChargeKg:F1}kg | Spore={alembic.SporeHerbChargeKg:F1}kg | " +
                        $"Tincture={alembic.DripRateMlPerSec:F1}mL/s ({alembic.CollectedTinctureMl:F0}mL, {alembic.FilledTincturePhials} phials, Pot={alembic.TincturePotency01:P0}) | " +
                        $"Relief={alembic.HearthOverheatRelief01:P0} ({alembic.ReliefVentFluxWatts:F0}W) | Buoyancy={alembic.CavernVaporBuoyancyMps:F1}m/s[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Amber fume alembic #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingAmberAlembicRequests.Enqueue(new AmberAlembicCommandRequest(
                    AmberAlembicCommandKind.Reset, 0u, SVector3.Zero, AmberAlembicMode.Dormant, AmberResinChargeKind.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued amber fume alembics reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /alembic [status|spawn [pine|glowcap|mycelium|goldleaf|vipermoss] [flow01]|resin [id] [kind] [resinKg] [sporeKg]|coil [id] [flow01]|vent [id] [lift01]|collect [id]|scour [id]|mode [id] [simmer|condense|steep|relief|purge|dormant]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindAmberAlembicInSnapshot(
        AmberFumeAlembicSnapshot snap,
        uint alembicId,
        out AmberFumeAlembicNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.AlembicCount, snap.Alembics.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Alembics[i].IsActive != 0 && snap.Alembics[i].AlembicId == alembicId)
                {
                    found = snap.Alembics[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyAmberAlembicCommandLocked(AmberAlembicCommandRequest req)
    {
        if (_amberAlembicEngine == null) return;
        switch (req.Kind)
        {
            case AmberAlembicCommandKind.Spawn:
            {
                uint id = _amberAlembicEngine.RegisterAlembic(
                    req.Position,
                    facingYawRad: 0.0f,
                    condenserCoilFlow01: req.FloatA,
                    resinKind: req.ResinKind,
                    initialRetortTempK: req.FloatB,
                    initialResinKg: 18.0f,
                    initialSporeHerbKg: 6.5f,
                    mode: req.Mode);
                if (id != 0u) _inspectedAmberAlembicId = id;
                break;
            }
            case AmberAlembicCommandKind.LoadResin:
                _amberAlembicEngine.LoadAmberResinCharge(req.AlembicId, req.ResinKind, req.FloatA, req.FloatB);
                break;
            case AmberAlembicCommandKind.SetCoilFlow:
                _amberAlembicEngine.SetCondenserCoilFlow(req.AlembicId, req.FloatA);
                break;
            case AmberAlembicCommandKind.VentSeal:
                _amberAlembicEngine.VentPressureSeal(req.AlembicId, req.FloatA);
                break;
            case AmberAlembicCommandKind.CollectPhials:
                _amberAlembicEngine.CollectTincturePhials(req.AlembicId);
                break;
            case AmberAlembicCommandKind.ScourCoil:
                _amberAlembicEngine.ScourVerdigrisCoil(req.AlembicId);
                break;
            case AmberAlembicCommandKind.SetMode:
                _amberAlembicEngine.SetAlembicMode(req.AlembicId, req.Mode);
                break;
            case AmberAlembicCommandKind.Reset:
                _amberAlembicEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralAmberAlembicAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private static AmberResinChargeKind ParseAmberResinKind(string token) => token.ToLowerInvariant() switch
    {
        "pine" or "sap" => AmberResinChargeKind.PineAmberSap,
        "mycelium" or "pitch" => AmberResinChargeKind.DeepMyceliumPitch,
        "goldleaf" or "balm" or "runic" => AmberResinChargeKind.RunicGoldleafBalm,
        "vipermoss" or "moss" or "tallow" => AmberResinChargeKind.ViperMossTallow,
        "none" or "empty" => AmberResinChargeKind.None,
        _ => AmberResinChargeKind.GlowCapSporeResin
    };

    private static AmberAlembicMode ParseAmberAlembicMode(string token) => token.ToLowerInvariant() switch
    {
        "simmer" or "boil" => AmberAlembicMode.SimmeringRetort,
        "steep" or "spore" => AmberAlembicMode.SporeSteeping,
        "relief" or "hearth" => AmberAlembicMode.HearthReliefDraft,
        "purge" or "vent" => AmberAlembicMode.SealPurging,
        "dormant" or "off" => AmberAlembicMode.Dormant,
        _ => AmberAlembicMode.SerpentineCondensing
    };
}
