using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreKilnFrame = Chimera.Core.Physics.CinderCrucibleKilnSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="CinderCrucibleKilnEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> refractory firebrick kilns, articulated tuyere draft-shutters,
/// tilting runic slag cupels, vitrifying ceramic glaze vessels, and rising ash-flue / water-quench
/// steam plumes using procedural bump-mapped <see cref="ShaderMaterial"/>s (<c>cull_back</c>,
/// <c>depth_draw_opaque</c>, <c>CastShadow = On</c>), displays per-kiln <see cref="Label3D"/> readouts,
/// exposes an F3 summary line, and handles
/// <c>/cinderkiln [status|spawn|shutter|charge|glaze|quench|skim|purge|mode|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum CinderKilnCommandKind : byte
    {
        Spawn = 0,
        SetShutter = 1,
        LoadCharge = 2,
        LoadGlaze = 3,
        TriggerQuench = 4,
        SkimSlag = 5,
        PurgeFlue = 6,
        SetMode = 7,
        Reset = 8
    }

    private readonly record struct CinderKilnCommandRequest(
        CinderKilnCommandKind Kind,
        uint KilnId,
        SVector3 Position,
        CinderKilnMode Mode,
        CupelChargeKind ChargeKind,
        float FloatA,
        float FloatB,
        int IntA);

    private readonly object _cinderKilnLock = new();
    private CinderCrucibleKilnEngine? _cinderKilnEngine;
    private readonly CinderCrucibleKilnSnapshot _cinderKilnFallbackSnapshot = new();
    private readonly ConcurrentQueue<CinderKilnCommandRequest> _pendingCinderKilnRequests = new();
    private bool _cinderKilnInitialized;
    private uint _inspectedCinderKilnId = 1u;

    private Node3D? _cinderKilnRoot;
    private ArrayMesh? _cinderDomeMesh;
    private ArrayMesh? _cinderShutterMesh;
    private ArrayMesh? _cinderCupelMesh;
    private ArrayMesh? _cinderGlazeVesselMesh;
    private ArrayMesh? _cinderFluePlumeMesh;

    private readonly ShaderMaterial?[] _cinderBrickMaterials = new ShaderMaterial?[CinderCrucibleKilnEngine.MaxKilns];
    private readonly ShaderMaterial?[] _cinderShutterMaterials = new ShaderMaterial?[CinderCrucibleKilnEngine.MaxKilns];
    private readonly ShaderMaterial?[] _cinderCupelMaterials = new ShaderMaterial?[CinderCrucibleKilnEngine.MaxKilns];
    private readonly ShaderMaterial?[] _cinderGlazeMaterials = new ShaderMaterial?[CinderCrucibleKilnEngine.MaxKilns];
    private readonly ShaderMaterial?[] _cinderPlumeMaterials = new ShaderMaterial?[CinderCrucibleKilnEngine.MaxFluePlumes];

    private readonly Node3D?[] _cinderKilnRoots = new Node3D?[CinderCrucibleKilnEngine.MaxKilns];
    private readonly MeshInstance3D?[] _cinderDomeMeshes = new MeshInstance3D?[CinderCrucibleKilnEngine.MaxKilns];
    private readonly MeshInstance3D?[] _cinderShutterMeshes = new MeshInstance3D?[CinderCrucibleKilnEngine.MaxKilns];
    private readonly MeshInstance3D?[] _cinderCupelMeshes = new MeshInstance3D?[CinderCrucibleKilnEngine.MaxKilns];
    private readonly MeshInstance3D?[,] _cinderVesselMeshes = new MeshInstance3D?[CinderCrucibleKilnEngine.MaxKilns, 4];
    private readonly Label3D?[] _cinderKilnLabels = new Label3D?[CinderCrucibleKilnEngine.MaxKilns];
    private readonly MeshInstance3D?[] _cinderPlumeMeshes = new MeshInstance3D?[CinderCrucibleKilnEngine.MaxFluePlumes];

    private ulong _lastCinderLabelRefreshTick = ulong.MaxValue;
    private uint _lastCinderInspectedRenderId = uint.MaxValue;

    public DoubleBufferedSnapshot<CinderCrucibleKilnSnapshot>? CinderCrucibleKilnSnapshotBuffer =>
        _cinderKilnEngine?.SnapshotBuffer;

    public CinderCrucibleKilnSnapshot LatestCinderCrucibleKilnSnapshot =>
        _cinderKilnEngine?.SnapshotBuffer.Current ?? _cinderKilnFallbackSnapshot;

    public void InitCinderCrucibleKilns()
    {
        SVector3 anchorCupelKiln = ResolveProceduralCinderKilnAnchor(
            _shelterCenterPos.X + 11.5f,
            _shelterCenterPos.Z + 6.5f);
        SVector3 anchorGlazeFurnace = ResolveProceduralCinderKilnAnchor(
            _shelterCenterPos.X + 15.5f,
            _shelterCenterPos.Z + 3.5f);

        lock (_cinderKilnLock)
        {
            _cinderKilnEngine ??= new CinderCrucibleKilnEngine();
            _cinderKilnEngine.Reset();
            _cinderKilnEngine.AttachFluxBus(_causalFluxBus);
            _cinderKilnEngine.AttachUnifiedField(_unifiedPotentialField);
            _cinderKilnEngine.AttachDfThermodynamics(
                _workOrderDfThermo,
                new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            uint idCupel = _cinderKilnEngine.RegisterKiln(
                anchorCupelKiln,
                facingYawRad: -0.40f,
                tuyereShutterOpen01: 0.78f,
                chargeKind: CupelChargeKind.RunicBronzeOre,
                initialFirebrickTempK: 940.0f,
                initialFuelKg: 32.0f,
                mode: CinderKilnMode.CupelSmelting,
                glazeBatchCount: 2);

            _cinderKilnEngine.RegisterKiln(
                anchorGlazeFurnace,
                facingYawRad: -0.85f,
                tuyereShutterOpen01: 0.86f,
                chargeKind: CupelChargeKind.CinnabarSilicaGlaze,
                initialFirebrickTempK: 1110.0f,
                initialFuelKg: 36.0f,
                mode: CinderKilnMode.GlazeVitrifying,
                glazeBatchCount: 6);

            if (idCupel != 0u) _inspectedCinderKilnId = idCupel;

            _cinderKilnEngine.Step(0UL, _voxelWorld, _unifiedPotentialField, _workOrderDfThermo, _causalFluxBus);
            _cinderKilnInitialized = true;
        }
    }

    public void StepCinderCrucibleKilnsInWorker(ulong microTick)
    {
        if (!_cinderKilnInitialized)
        {
            InitCinderCrucibleKilns();
        }

        lock (_cinderKilnLock)
        {
            if (_cinderKilnEngine == null) return;

            while (_pendingCinderKilnRequests.TryDequeue(out CinderKilnCommandRequest req))
            {
                ApplyCinderKilnCommandLocked(req);
            }

            _cinderKilnEngine.UpdateSimulation(
                microTick,
                CinderCrucibleKilnEngine.FixedDeltaTime,
                _voxelWorld,
                _unifiedPotentialField,
                _workOrderDfThermo,
                _causalFluxBus);
        }
    }

    public void RenderCinderCrucibleKilns()
    {
        CinderCrucibleKilnSnapshot snap = LatestCinderCrucibleKilnSnapshot;
        if (!snap.Initialized) return;

        EnsureCinderKilnVisualRoot();
        if (_cinderKilnRoot == null ||
            _cinderDomeMesh == null ||
            _cinderShutterMesh == null ||
            _cinderCupelMesh == null ||
            _cinderGlazeVesselMesh == null ||
            _cinderFluePlumeMesh == null)
        {
            return;
        }

        _cinderKilnRoot.Visible = !_isPaused && snap.KilnCount > 0;
        if (!_cinderKilnRoot.Visible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * CinderCrucibleKilnEngine.FixedDeltaTime;
        bool refreshLabels = _lastCinderLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastCinderLabelRefreshTick >= 15UL ||
                             _lastCinderInspectedRenderId != _inspectedCinderKilnId;
        if (refreshLabels)
        {
            _lastCinderLabelRefreshTick = tick;
            _lastCinderInspectedRenderId = _inspectedCinderKilnId;
        }

        for (int i = 0; i < CinderCrucibleKilnEngine.MaxKilns; i++)
        {
            bool active = i < snap.KilnCount && snap.Kilns[i].IsActive != 0;
            if (!active)
            {
                if (_cinderKilnRoots[i] != null) _cinderKilnRoots[i]!.Visible = false;
                continue;
            }

            ref readonly CinderCrucibleKilnNode kiln = ref snap.Kilns[i];
            EnsureCinderKilnVisual(i);

            Node3D kilnRoot = _cinderKilnRoots[i]!;
            MeshInstance3D shutter = _cinderShutterMeshes[i]!;
            MeshInstance3D cupel = _cinderCupelMeshes[i]!;
            ShaderMaterial brickMat = _cinderBrickMaterials[i]!;
            ShaderMaterial shutterMat = _cinderShutterMaterials[i]!;
            ShaderMaterial cupelMat = _cinderCupelMaterials[i]!;
            ShaderMaterial glazeMat = _cinderGlazeMaterials[i]!;
            Label3D label = _cinderKilnLabels[i]!;

            kilnRoot.Visible = true;
            kilnRoot.GlobalPosition = new GVector3(kiln.Position.X, kiln.Position.Y, kiln.Position.Z);
            kilnRoot.Rotation = new GVector3(0.0f, kiln.FacingYawRad, 0.0f);

            float brickHeat01 = Math.Clamp(
                (kiln.FirebrickTempK - CinderCrucibleKilnEngine.AmbientCavernTempK) / 1180.0f,
                0.0f,
                1.0f);

            brickMat.SetShaderParameter(ApparatusUniforms.Get("u_brick_heat01"), brickHeat01);
            brickMat.SetShaderParameter(ApparatusUniforms.Get("u_ash_clog01"), kiln.FlueAshClog01);
            brickMat.SetShaderParameter(ApparatusUniforms.Get("u_quench01"), kiln.SteamBurstIntensity01);
            brickMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (kiln.KilnId * 0.4f));

            // Articulated tuyere draft-shutter swings and slides open smoothly
            shutter.Position = new GVector3(0.0f, 0.34f + (0.28f * kiln.TuyereShutterOpen01), 0.94f);
            shutter.Rotation = new GVector3(-kiln.TuyereShutterOpen01 * 0.52f, 0.0f, 0.0f);
            shutterMat.SetShaderParameter(ApparatusUniforms.Get("u_shutter_open01"), kiln.TuyereShutterOpen01);
            shutterMat.SetShaderParameter(ApparatusUniforms.Get("u_brick_heat01"), brickHeat01);

            // Runic slag cupel sits in hearth cradle and tilts when skimming/tapping
            cupel.Position = new GVector3(-0.78f, 0.46f, 0.72f);
            cupel.Rotation = new GVector3(kiln.CupelTiltingAngleRad, 0.0f, 0.0f);
            cupelMat.SetShaderParameter(ApparatusUniforms.Get("u_brick_heat01"), brickHeat01);
            cupelMat.SetShaderParameter(ApparatusUniforms.Get("u_molten01"), kiln.MoltenPoolFraction01);
            cupelMat.SetShaderParameter(ApparatusUniforms.Get("u_slag_sep01"), kiln.SlagTapFraction01);
            cupelMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            // Ceramic glaze vessels on side hearth shelf show progressive vitrification sheen
            glazeMat.SetShaderParameter(ApparatusUniforms.Get("u_vitrify01"), kiln.GlazeVitrification01);
            glazeMat.SetShaderParameter(ApparatusUniforms.Get("u_luster01"), kiln.GlazeLuster01);
            glazeMat.SetShaderParameter(ApparatusUniforms.Get("u_brick_heat01"), brickHeat01);
            glazeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            int showVessels = Math.Clamp(kiln.GlazeBatchCount > 0 ? kiln.GlazeBatchCount : kiln.VitrifiedVesselCount, 0, 4);
            for (int v = 0; v < 4; v++)
            {
                MeshInstance3D vessel = _cinderVesselMeshes[i, v]!;
                vessel.Visible = v < showVessels;
            }

            if (refreshLabels)
            {
                string inspectTag = kiln.KilnId == _inspectedCinderKilnId ? " [INSPECTED]" : string.Empty;
                string hearthTag = kiln.HasMagmaHearthBelow != 0 ? "MAGMA-HEARTH" : "CINDER-FIRE";
                label.Position = new GVector3(0.0f, 3.85f, 0.0f);
                label.Text =
                    $"CINDER CRUCIBLE KILN #{kiln.KilnId} [{kiln.OperationalState} | {kiln.Mode}]{inspectTag}\n" +
                    $"Brick={kiln.FirebrickTempK:F0}K ({kiln.FirebrickTempC:F0}C) | {hearthTag} | Tuyere={kiln.TuyereShutterOpen01:P0} ({kiln.TuyereDraftVelocityMps:F1}m/s)\n" +
                    $"Cupel={kiln.ChargeKind} ({kiln.CupelChargeMassKg:F1}kg, Melt={kiln.MoltenPoolFraction01:P0}, SlagSep={kiln.SlagTapFraction01:P0}) | Yield={kiln.RefinedMetalYieldKg:F1}kg\n" +
                    $"Glaze={kiln.GlazeBatchCount}raw/{kiln.VitrifiedVesselCount}vit ({kiln.GlazeVitrification01:P0}) | QuenchSteam={kiln.TotalSteamQuenchedKg:F1}kg | Ash={kiln.FlueAshClog01:P0}";
            }
        }

        for (int p = 0; p < CinderCrucibleKilnEngine.MaxFluePlumes; p++)
        {
            bool activePlume = p < snap.FluePlumeCount && snap.FluePlumes[p].IsActive != 0;
            if (!activePlume)
            {
                if (_cinderPlumeMeshes[p] != null) _cinderPlumeMeshes[p]!.Visible = false;
                continue;
            }

            ref readonly CinderFluePlumeNode plume = ref snap.FluePlumes[p];
            EnsureCinderPlumeVisual(p);

            MeshInstance3D plumeMesh = _cinderPlumeMeshes[p]!;
            ShaderMaterial plumeMat = _cinderPlumeMaterials[p]!;
            plumeMesh.Visible = true;

            float height = MathF.Max(0.45f, plume.PlumeApex.Y - plume.Origin.Y);
            float radius = MathF.Max(0.24f, plume.RadiusMeters);
            plumeMesh.GlobalPosition = new GVector3(plume.Origin.X, plume.Origin.Y, plume.Origin.Z);
            plumeMesh.Scale = new GVector3(radius, height, radius);

            float flueHeat01 = Math.Clamp(
                (plume.FlueTempK - CinderCrucibleKilnEngine.AmbientCavernTempK) / 820.0f,
                0.0f,
                1.0f);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_steam01"), plume.SteamDensity01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_ash01"), plume.AshDensity01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_flue_heat01"), flueHeat01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (p * 0.6f));
        }
    }

    public string BuildCinderCrucibleKilnsDebugLine()
    {
        CinderCrucibleKilnSnapshot snap = LatestCinderCrucibleKilnSnapshot;
        if (!snap.Initialized) return "Cinder Crucible Kilns: Dormant";
        CoreKilnFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Cinder Crucible Kilns: {f.ActiveKilnCount} (Firing:{f.FiringKilnCount} Vitrified:{f.VitrifiedKilnCount} SteamBursts:{f.ActiveQuenchBurstCount}) | " +
            $"MeanBrick={f.MeanFirebrickTempK:F0}K | Peak={f.PeakFirebrickTempK:F0}K | Metal={f.TotalMoltenMetalYieldKg:F1}kg | " +
            $"Slag={f.TotalSlagSkimmedKg:F1}kg | Glazed={f.TotalVitrifiedVessels} | Steam={f.TotalSteamBurstMassKg:F1}kg [/cinderkiln]");
    }

    public bool TryHandleCinderCrucibleCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#ffae66]{BuildCinderCrucibleKilnsDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralCinderKilnAnchor(_cameraController.HeroPosition.X + 3.5f, _cameraController.HeroPosition.Z + 3.5f)
                    : ResolveProceduralCinderKilnAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z + 6.5f);
                CupelChargeKind charge = parts.Length >= 3 ? ParseCupelChargeKind(parts[2]) : CupelChargeKind.RunicBronzeOre;
                float shutter = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedShutter)
                    ? parsedShutter
                    : 0.78f;
                _pendingCinderKilnRequests.Enqueue(new CinderKilnCommandRequest(
                    CinderKilnCommandKind.Spawn, 0u, p, CinderKilnMode.CupelSmelting, charge, shutter, 920.0f, 4));
                _commandChat?.AddLogMessage($"[color=#ffae66]Queued cinder crucible kiln erection ({charge}, tuyere={shutter:P0}).[/color]");
                return true;
            }

            case "shutter":
            {
                uint kid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedCinderKilnId;
                float open01 = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedOpen)
                    ? parsedOpen
                    : 0.85f;
                _pendingCinderKilnRequests.Enqueue(new CinderKilnCommandRequest(
                    CinderKilnCommandKind.SetShutter, kid, SVector3.Zero, CinderKilnMode.CupelSmelting, CupelChargeKind.None, open01, 0.0f, 0));
                _commandChat?.AddLogMessage($"[color=#ffae66]Queued tuyere draft-shutter ({open01:P0}) on cinder kiln #{kid}.[/color]");
                return true;
            }

            case "charge":
            {
                uint kid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedCinderKilnId;
                CupelChargeKind charge = parts.Length >= 4 ? ParseCupelChargeKind(parts[3]) : CupelChargeKind.RunicBronzeOre;
                float massKg = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedMass)
                    ? parsedMass
                    : 16.0f;
                float fuelKg = parts.Length >= 6 && float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFuel)
                    ? parsedFuel
                    : 14.0f;
                _pendingCinderKilnRequests.Enqueue(new CinderKilnCommandRequest(
                    CinderKilnCommandKind.LoadCharge, kid, SVector3.Zero, CinderKilnMode.CupelSmelting, charge, massKg, fuelKg, 0));
                _commandChat?.AddLogMessage($"[color=#ffae66]Queued cupel charge {charge} ({massKg:F1}kg, +{fuelKg:F1}kg cinder fuel) on kiln #{kid}.[/color]");
                return true;
            }

            case "glaze":
            {
                uint kid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedCinderKilnId;
                int count = parts.Length >= 4 && int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedCount)
                    ? parsedCount
                    : 6;
                _pendingCinderKilnRequests.Enqueue(new CinderKilnCommandRequest(
                    CinderKilnCommandKind.LoadGlaze, kid, SVector3.Zero, CinderKilnMode.GlazeVitrifying, CupelChargeKind.CinnabarSilicaGlaze, 0.0f, 0.0f, count));
                _commandChat?.AddLogMessage($"[color=#ffae66]Queued {count} raw ceramic vessels for ember-glaze vitrification in kiln #{kid}.[/color]");
                return true;
            }

            case "quench":
            {
                uint kid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedCinderKilnId;
                float waterKg = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedWater)
                    ? parsedWater
                    : 18.0f;
                _pendingCinderKilnRequests.Enqueue(new CinderKilnCommandRequest(
                    CinderKilnCommandKind.TriggerQuench, kid, SVector3.Zero, CinderKilnMode.WaterQuenching, CupelChargeKind.None, waterKg, 0.0f, 0));
                _commandChat?.AddLogMessage($"[color=#8fd6ff]Queued water-quench steam burst ({waterKg:F1}kg) on cinder kiln #{kid}.[/color]");
                return true;
            }

            case "skim":
            {
                uint kid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedCinderKilnId;
                _pendingCinderKilnRequests.Enqueue(new CinderKilnCommandRequest(
                    CinderKilnCommandKind.SkimSlag, kid, SVector3.Zero, CinderKilnMode.CupelSmelting, CupelChargeKind.None, 0.0f, 0.0f, 0));
                _commandChat?.AddLogMessage($"[color=#ffae66]Queued runic cupel slag-skim &amp; tap on kiln #{kid}.[/color]");
                return true;
            }

            case "purge":
            {
                uint kid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedCinderKilnId;
                _pendingCinderKilnRequests.Enqueue(new CinderKilnCommandRequest(
                    CinderKilnCommandKind.PurgeFlue, kid, SVector3.Zero, CinderKilnMode.AshFluePurging, CupelChargeKind.None, 0.0f, 0.0f, 0));
                _commandChat?.AddLogMessage($"[color=#ffae66]Queued ash-flue soot purge on cinder kiln #{kid}.[/color]");
                return true;
            }

            case "mode":
            {
                uint kid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedCinderKilnId;
                CinderKilnMode mode = parts.Length >= 4 ? ParseKilnMode(parts[3]) : CinderKilnMode.CupelSmelting;
                _pendingCinderKilnRequests.Enqueue(new CinderKilnCommandRequest(
                    CinderKilnCommandKind.SetMode, kid, SVector3.Zero, mode, CupelChargeKind.None, 0.0f, 0.0f, 0));
                _commandChat?.AddLogMessage($"[color=#ffae66]Queued firing mode {mode} on cinder kiln #{kid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedCinderKilnId;
                _inspectedCinderKilnId = targetId;
                CinderCrucibleKilnSnapshot snap = LatestCinderCrucibleKilnSnapshot;
                if (TryFindCinderKilnInSnapshot(snap, targetId, out CinderCrucibleKilnNode kiln))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#ffae66]Cinder Kiln #{kiln.KilnId} [{kiln.OperationalState} | {kiln.Mode}] " +
                        $"Firebrick={kiln.FirebrickTempK:F0}K ({kiln.FirebrickTempC:F0}C) | Tuyere={kiln.TuyereShutterOpen01:P0} ({kiln.TuyereDraftVelocityMps:F1}m/s) | " +
                        $"Fuel={kiln.FuelChargeKg:F1}kg | Cupel={kiln.ChargeKind} {kiln.CupelChargeMassKg:F1}kg (Melt={kiln.MoltenPoolFraction01:P0}, SlagSep={kiln.SlagTapFraction01:P0}) | " +
                        $"Metal={kiln.RefinedMetalYieldKg:F1}kg | Slag={kiln.SlagSkimMassKg:F1}kg | Glaze={kiln.VitrifiedVesselCount}vit ({kiln.GlazeVitrification01:P0}) | " +
                        $"Steam={kiln.TotalSteamQuenchedKg:F1}kg | FlueReject={kiln.AshFlueHeatRejectionWatts:F0}W[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Cinder crucible kiln #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingCinderKilnRequests.Enqueue(new CinderKilnCommandRequest(
                    CinderKilnCommandKind.Reset, 0u, SVector3.Zero, CinderKilnMode.Dormant, CupelChargeKind.None, 0.0f, 0.0f, 0));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued cinder crucible kilns reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /cinderkiln [status|spawn [charge] [shutter01]|shutter [id] [open01]|charge [id] [bronze|glaze|iron|obsidian|adamant] [massKg] [fuelKg]|glaze [id] [count]|quench [id] [waterKg]|skim [id]|purge [id]|mode [id] [preheat|cupel|glaze|quench|purge|dormant]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindCinderKilnInSnapshot(
        CinderCrucibleKilnSnapshot snap,
        uint kilnId,
        out CinderCrucibleKilnNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.KilnCount, snap.Kilns.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Kilns[i].IsActive != 0 && snap.Kilns[i].KilnId == kilnId)
                {
                    found = snap.Kilns[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyCinderKilnCommandLocked(CinderKilnCommandRequest req)
    {
        if (_cinderKilnEngine == null) return;
        switch (req.Kind)
        {
            case CinderKilnCommandKind.Spawn:
            {
                uint id = _cinderKilnEngine.RegisterKiln(
                    req.Position,
                    facingYawRad: 0.0f,
                    tuyereShutterOpen01: req.FloatA,
                    chargeKind: req.ChargeKind,
                    initialFirebrickTempK: req.FloatB,
                    initialFuelKg: 28.0f,
                    mode: req.Mode,
                    glazeBatchCount: req.IntA);
                if (id != 0u) _inspectedCinderKilnId = id;
                break;
            }
            case CinderKilnCommandKind.SetShutter:
                _cinderKilnEngine.SetTuyereShutter(req.KilnId, req.FloatA);
                break;
            case CinderKilnCommandKind.LoadCharge:
                _cinderKilnEngine.LoadCupelCharge(req.KilnId, req.ChargeKind, req.FloatA, req.FloatB);
                break;
            case CinderKilnCommandKind.LoadGlaze:
                _cinderKilnEngine.LoadGlazeBatch(req.KilnId, req.IntA);
                break;
            case CinderKilnCommandKind.TriggerQuench:
                _cinderKilnEngine.TriggerWaterQuench(req.KilnId, req.FloatA);
                break;
            case CinderKilnCommandKind.SkimSlag:
                _cinderKilnEngine.SkimSlagAndTapCupel(req.KilnId);
                break;
            case CinderKilnCommandKind.PurgeFlue:
                _cinderKilnEngine.PurgeAshFlue(req.KilnId);
                break;
            case CinderKilnCommandKind.SetMode:
                _cinderKilnEngine.SetKilnMode(req.KilnId, req.Mode);
                break;
            case CinderKilnCommandKind.Reset:
                _cinderKilnEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralCinderKilnAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private static CupelChargeKind ParseCupelChargeKind(string token) => token.ToLowerInvariant() switch
    {
        "glaze" or "cinnabar" or "silica" => CupelChargeKind.CinnabarSilicaGlaze,
        "iron" or "bloom" => CupelChargeKind.SlagIronBloom,
        "obsidian" or "frit" => CupelChargeKind.ObsidianFrit,
        "adamant" or "clay" => CupelChargeKind.AdamantFluxClay,
        "none" or "empty" => CupelChargeKind.None,
        _ => CupelChargeKind.RunicBronzeOre
    };

    private static CinderKilnMode ParseKilnMode(string token) => token.ToLowerInvariant() switch
    {
        "preheat" or "brick" => CinderKilnMode.PreheatingBrick,
        "glaze" or "vitrify" => CinderKilnMode.GlazeVitrifying,
        "quench" or "steam" => CinderKilnMode.WaterQuenching,
        "purge" or "ash" => CinderKilnMode.AshFluePurging,
        "dormant" or "off" => CinderKilnMode.Dormant,
        _ => CinderKilnMode.CupelSmelting
    };
}
