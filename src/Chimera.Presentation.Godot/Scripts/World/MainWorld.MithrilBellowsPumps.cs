using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CorePumpFrame = Chimera.Core.Physics.MithrilBellowsPumpSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="MithrilBellowsPumpEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> dwarven basalt shaft collars, rocking counterweight walking-beams,
/// phase-opposed oiled-leather &amp; mithril-hoop bellows cylinders, hinged bronze clack-valve check flaps,
/// riveted mithril air-vessel surge domes, and deep-shaft dewatering spout jets with procedural bump-mapped
/// <see cref="ShaderMaterial"/>s (<c>cull_back</c>, <c>depth_draw_opaque</c>, <c>CastShadow = On</c>),
/// displays per-pump <see cref="Label3D"/> hydraulic telemetry, exposes an F3 debug line,
/// and handles <c>/bellowspump [status|spawn|mode|power|counterweight|depth|air|scour|seal|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum BellowsPumpCommandKind : byte
    {
        Spawn = 0,
        SetMode = 1,
        SetPower = 2,
        SetCounterweight = 3,
        SetDepth = 4,
        ReinflateAir = 5,
        ScourFlush = 6,
        SetSealGrade = 7,
        Reset = 8
    }

    private readonly record struct BellowsPumpCommandRequest(
        BellowsPumpCommandKind Kind,
        uint PumpId,
        SVector3 Position,
        MithrilBellowsDriveMode DriveMode,
        MithrilBellowsSealGrade SealGrade,
        float FloatA,
        float FloatB);

    private readonly object _bellowsPumpLock = new();
    private MithrilBellowsPumpEngine? _bellowsPumpEngine;
    private readonly MithrilBellowsPumpSnapshot _bellowsPumpFallbackSnapshot = new();
    private readonly ConcurrentQueue<BellowsPumpCommandRequest> _pendingBellowsPumpRequests = new();
    private bool _bellowsPumpInitialized;
    private uint _inspectedBellowsPumpId = 1u;

    private Node3D? _bellowsPumpRoot;
    private ArrayMesh? _bellowsFrameMesh;
    private ArrayMesh? _bellowsWalkingBeamMesh;
    private ArrayMesh? _bellowsChamberMesh;
    private ArrayMesh? _bellowsClackFlapMesh;
    private ArrayMesh? _bellowsAirVesselMesh;
    private ArrayMesh? _bellowsDischargeJetMesh;

    private readonly ShaderMaterial?[] _bellowsFrameMaterials = new ShaderMaterial?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly ShaderMaterial?[] _bellowsBeamMaterials = new ShaderMaterial?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly ShaderMaterial?[] _bellowsChamberMaterials = new ShaderMaterial?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly ShaderMaterial?[] _bellowsAirVesselMaterials = new ShaderMaterial?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly ShaderMaterial?[] _bellowsJetMaterials = new ShaderMaterial?[MithrilBellowsPumpEngine.MaxDischargePlumes];

    private readonly Node3D?[] _bellowsNodeRoots = new Node3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _bellowsFrameMeshes = new MeshInstance3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _bellowsBeamMeshes = new MeshInstance3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _bellowsUpperMeshes = new MeshInstance3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _bellowsLowerMeshes = new MeshInstance3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _bellowsSuctionUpperFlaps = new MeshInstance3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _bellowsDischargeUpperFlaps = new MeshInstance3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _bellowsSuctionLowerFlaps = new MeshInstance3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _bellowsDischargeLowerFlaps = new MeshInstance3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _bellowsAirVesselMeshes = new MeshInstance3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly Label3D?[] _bellowsLabels = new Label3D?[MithrilBellowsPumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _bellowsJetMeshes = new MeshInstance3D?[MithrilBellowsPumpEngine.MaxDischargePlumes];

    private ulong _lastBellowsLabelRefreshTick = ulong.MaxValue;
    private uint _lastBellowsInspectedRenderId = uint.MaxValue;

    public DoubleBufferedSnapshot<MithrilBellowsPumpSnapshot>? MithrilBellowsPumpSnapshotBuffer =>
        _bellowsPumpEngine?.SnapshotBuffer;

    public MithrilBellowsPumpSnapshot LatestMithrilBellowsPumpSnapshot =>
        _bellowsPumpEngine?.SnapshotBuffer.Current ?? _bellowsPumpFallbackSnapshot;

    public void InitMithrilBellowsPumps()
    {
        SVector3 anchorShaftPump = ResolveProceduralBellowsPumpAnchor(
            _shelterCenterPos.X + 12.5f,
            _shelterCenterPos.Z + 8.0f);
        SVector3 anchorDeepSumpPump = ResolveProceduralBellowsPumpAnchor(
            _shelterCenterPos.X + 16.5f,
            _shelterCenterPos.Z + 4.5f);

        lock (_bellowsPumpLock)
        {
            _bellowsPumpEngine ??= new MithrilBellowsPumpEngine();
            _bellowsPumpEngine.Reset();
            _bellowsPumpEngine.AttachFluxBus(_causalFluxBus);
            _bellowsPumpEngine.AttachUnifiedField(_unifiedPotentialField);
            _bellowsPumpEngine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            uint idShaft = _bellowsPumpEngine.RegisterPump(
                anchorShaftPump,
                facingYawRad: -0.35f,
                shaftDepthMeters: 16.0f,
                drivePower01: 0.82f,
                counterweightMassKg: 760.0f,
                airPrechargeKPa: 260.0f,
                sealGrade: MithrilBellowsSealGrade.MithrilGasketed,
                driveMode: MithrilBellowsDriveMode.WaterwheelBeam);

            _bellowsPumpEngine.RegisterPump(
                anchorDeepSumpPump,
                facingYawRad: 0.55f,
                shaftDepthMeters: 28.0f,
                drivePower01: 0.88f,
                counterweightMassKg: 1120.0f,
                airPrechargeKPa: 320.0f,
                sealGrade: MithrilBellowsSealGrade.RuneBoundVellum,
                driveMode: MithrilBellowsDriveMode.RunicCounterweight);

            if (idShaft != 0u) _inspectedBellowsPumpId = idShaft;

            _bellowsPumpEngine.Step(
                0UL,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _unifiedPotentialField,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);
            _bellowsPumpInitialized = true;
        }
    }

    public void StepMithrilBellowsPumps(ulong microTickIndex)
    {
        if (!_bellowsPumpInitialized)
        {
            InitMithrilBellowsPumps();
        }

        lock (_bellowsPumpLock)
        {
            if (_bellowsPumpEngine == null) return;

            _bellowsPumpEngine.AttachFluxBus(_causalFluxBus);
            _bellowsPumpEngine.AttachUnifiedField(_unifiedPotentialField);
            _bellowsPumpEngine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            while (_pendingBellowsPumpRequests.TryDequeue(out BellowsPumpCommandRequest req))
            {
                ApplyBellowsPumpCommandLocked(req);
            }

            _bellowsPumpEngine.UpdateSimulation(
                microTickIndex,
                MithrilBellowsPumpEngine.FixedDeltaTime,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _unifiedPotentialField,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);
        }
    }

    public void UpdateMithrilBellowsPumpsVisuals()
    {
        MithrilBellowsPumpSnapshot snap = LatestMithrilBellowsPumpSnapshot;
        if (!snap.Initialized) return;

        EnsureBellowsPumpVisualRoot();
        if (_bellowsPumpRoot == null ||
            _bellowsFrameMesh == null ||
            _bellowsWalkingBeamMesh == null ||
            _bellowsChamberMesh == null ||
            _bellowsClackFlapMesh == null ||
            _bellowsAirVesselMesh == null ||
            _bellowsDischargeJetMesh == null)
        {
            return;
        }

        _bellowsPumpRoot.Visible = !_isPaused && snap.PumpCount > 0;
        if (!_bellowsPumpRoot.Visible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * MithrilBellowsPumpEngine.FixedDeltaTime;
        bool refreshLabels = _lastBellowsLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastBellowsLabelRefreshTick >= 15UL ||
                             _lastBellowsInspectedRenderId != _inspectedBellowsPumpId;
        if (refreshLabels)
        {
            _lastBellowsLabelRefreshTick = tick;
            _lastBellowsInspectedRenderId = _inspectedBellowsPumpId;
        }

        for (int i = 0; i < MithrilBellowsPumpEngine.MaxPumps; i++)
        {
            bool active = i < snap.PumpCount && snap.Pumps[i].IsActive != 0;
            if (!active)
            {
                if (_bellowsNodeRoots[i] != null) _bellowsNodeRoots[i]!.Visible = false;
                continue;
            }

            ref readonly MithrilBellowsPumpNode pump = ref snap.Pumps[i];
            EnsureBellowsPumpVisual(i);

            Node3D root = _bellowsNodeRoots[i]!;
            MeshInstance3D beamMesh = _bellowsBeamMeshes[i]!;
            MeshInstance3D upperBellows = _bellowsUpperMeshes[i]!;
            MeshInstance3D lowerBellows = _bellowsLowerMeshes[i]!;
            MeshInstance3D suctUpperFlap = _bellowsSuctionUpperFlaps[i]!;
            MeshInstance3D discUpperFlap = _bellowsDischargeUpperFlaps[i]!;
            MeshInstance3D suctLowerFlap = _bellowsSuctionLowerFlaps[i]!;
            MeshInstance3D discLowerFlap = _bellowsDischargeLowerFlaps[i]!;
            MeshInstance3D airVessel = _bellowsAirVesselMeshes[i]!;
            ShaderMaterial frameMat = _bellowsFrameMaterials[i]!;
            ShaderMaterial beamMat = _bellowsBeamMaterials[i]!;
            ShaderMaterial chamberMat = _bellowsChamberMaterials[i]!;
            ShaderMaterial vesselMat = _bellowsAirVesselMaterials[i]!;
            Label3D label = _bellowsLabels[i]!;

            root.Visible = true;
            root.GlobalPosition = new GVector3(pump.Position.X, pump.Position.Y, pump.Position.Z);
            root.Rotation = new GVector3(0.0f, pump.FacingYawRad, 0.0f);

            // Counterweight walking beam rocks around its trunnion pivot
            beamMesh.Position = new GVector3(0.0f, 1.88f, 0.0f);
            beamMesh.Rotation = new GVector3(pump.WalkingBeamAngleRad, 0.0f, 0.0f);

            // Double-acting leather-and-mithril bellows cylinders compress & expand in phase opposition
            float upperH = 0.48f + (0.76f * pump.UpperChamberVolume01);
            float lowerH = 0.48f + (0.76f * pump.LowerChamberVolume01);
            upperBellows.Position = new GVector3(-0.34f, 0.56f, 0.46f);
            upperBellows.Scale = new GVector3(1.0f, upperH, 1.0f);
            lowerBellows.Position = new GVector3(0.34f, 0.56f, 0.46f);
            lowerBellows.Scale = new GVector3(1.0f, lowerH, 1.0f);

            // Hinged bronze clack-valve check flaps swing cleanly with stroke pressure
            suctUpperFlap.Rotation = new GVector3(-0.85f * pump.SuctionUpperClack01, 0.0f, 0.0f);
            discUpperFlap.Rotation = new GVector3(0.85f * pump.DischargeUpperClack01, 0.0f, 0.0f);
            suctLowerFlap.Rotation = new GVector3(-0.85f * pump.SuctionLowerClack01, 0.0f, 0.0f);
            discLowerFlap.Rotation = new GVector3(0.85f * pump.DischargeLowerClack01, 0.0f, 0.0f);

            // Air-vessel surge dome pulses slightly under peak pressure
            float vesselPressure01 = Math.Clamp((pump.AirVesselPressureKPa - MithrilBellowsPumpEngine.StandardAtmKPa) / 550.0f, 0.0f, 1.0f);
            float domePulse = 1.0f + (0.045f * vesselPressure01) + (0.025f * pump.WaterHammerIndex01);
            airVessel.Position = new GVector3(0.0f, 0.88f, 1.02f);
            airVessel.Scale = new GVector3(domePulse, domePulse, domePulse);

            frameMat.SetShaderParameter(ApparatusUniforms.Get("u_silt_fouling01"), pump.SumpSiltFouling01);
            frameMat.SetShaderParameter(ApparatusUniforms.Get("u_wetness01"), pump.SumpWaterDepth01);
            frameMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (pump.PumpId * 0.25f));

            beamMat.SetShaderParameter(ApparatusUniforms.Get("u_drive_power01"), pump.DrivePower01);
            beamMat.SetShaderParameter(ApparatusUniforms.Get("u_hammer01"), pump.WaterHammerIndex01);
            beamMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            chamberMat.SetShaderParameter(ApparatusUniforms.Get("u_compression01"), pump.BellowsCompression01);
            chamberMat.SetShaderParameter(ApparatusUniforms.Get("u_seal_integrity01"), pump.SealIntegrity01);
            chamberMat.SetShaderParameter(ApparatusUniforms.Get("u_silt_fouling01"), pump.SumpSiltFouling01);
            chamberMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            vesselMat.SetShaderParameter(ApparatusUniforms.Get("u_pressure01"), vesselPressure01);
            vesselMat.SetShaderParameter(ApparatusUniforms.Get("u_damping01"), pump.SurgeDampingRatio01);
            vesselMat.SetShaderParameter(ApparatusUniforms.Get("u_hammer01"), pump.WaterHammerIndex01);
            vesselMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            if (refreshLabels)
            {
                string inspectTag = pump.PumpId == _inspectedBellowsPumpId ? " [INSPECTED]" : string.Empty;
                label.Position = new GVector3(0.0f, 3.25f, 0.0f);
                label.Text =
                    $"MITHRIL BELLOWS PUMP #{pump.PumpId} [{pump.OperationalState} | {pump.DriveMode}]{inspectTag}\n" +
                    $"Head={pump.StaticHeadMeters:F1}m ({pump.StaticHeadKPa:F0}kPa) | Flow={pump.SmoothedDischargeFlowLps:F1}L/s (Raw {pump.InstantPulseFlowLps:F1}L/s) | Tot={pump.TotalWaterDewateredM3:F2}m3\n" +
                    $"AirVessel={pump.AirVesselPressureKPa:F0}kPa (Pre {pump.AirVesselPrechargeKPa:F0}kPa) Damp={pump.SurgeDampingRatio01:P0} Hammer={pump.WaterHammerIndex01:P0}\n" +
                    $"SiltFoul={pump.SumpSiltFouling01:P0} | ClackLeak={pump.ClackLeakage01:P0} | Beam={pump.WalkingBeamAngleRad:F2}rad | Cwt={pump.CounterweightMassKg:F0}kg | {pump.SealGrade}";
            }
        }

        for (int p = 0; p < MithrilBellowsPumpEngine.MaxDischargePlumes; p++)
        {
            bool activePlume = p < snap.PlumeCount && snap.Plumes[p].IsActive != 0;
            if (!activePlume)
            {
                if (_bellowsJetMeshes[p] != null) _bellowsJetMeshes[p]!.Visible = false;
                continue;
            }

            ref readonly MithrilBellowsDischargePlume plume = ref snap.Plumes[p];
            EnsureBellowsDischargeJetVisual(p);

            MeshInstance3D jetMesh = _bellowsJetMeshes[p]!;
            ShaderMaterial jetMat = _bellowsJetMaterials[p]!;
            jetMesh.Visible = true;

            GVector3 origin = new GVector3(plume.SpoutOrigin.X, plume.SpoutOrigin.Y, plume.SpoutOrigin.Z);
            GVector3 apex = new GVector3(plume.PlumeApex.X, plume.PlumeApex.Y, plume.PlumeApex.Z);
            GVector3 span = apex - origin;
            float horizDist = MathF.Sqrt((span.X * span.X) + (span.Z * span.Z));
            float yaw = MathF.Atan2(span.X, span.Z);
            float radius = MathF.Max(0.14f, plume.RadiusMeters);

            jetMesh.GlobalPosition = origin;
            jetMesh.Rotation = new GVector3(0.0f, yaw, 0.0f);
            jetMesh.Scale = new GVector3(radius, MathF.Max(0.45f, MathF.Abs(span.Y)), MathF.Max(0.45f, horizDist));

            jetMat.SetShaderParameter(ApparatusUniforms.Get("u_flow01"), Math.Clamp(plume.DischargeFlowLps / 35.0f, 0.0f, 1.0f));
            jetMat.SetShaderParameter(ApparatusUniforms.Get("u_silt_turbidity01"), plume.SiltTurbidity01);
            jetMat.SetShaderParameter(ApparatusUniforms.Get("u_mist01"), plume.AirVesselMist01);
            jetMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (p * 0.4f));
        }
    }

    public string BuildMithrilBellowsPumpsDebugLine()
    {
        MithrilBellowsPumpSnapshot snap = LatestMithrilBellowsPumpSnapshot;
        if (!snap.Initialized) return "Mithril Bellows Pumps: Dormant";
        CorePumpFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Mithril Bellows Pumps: {f.ActivePumpCount} (Pumping:{f.PumpingCount} Cushioned:{f.CushionedCount} SiltFouled:{f.SiltFouledCount} Stalled:{f.StalledCount}) | " +
            $"MeanHead={f.MeanHeadPressureKPa:F0}kPa | Vessel={f.MeanAirVesselPressureKPa:F0}kPa | SiltFoul={f.MeanSiltFouling01:P0} | " +
            $"Flow={f.TotalDischargeFlowLps:F1}L/s | Dewatered={f.TotalWaterDewateredM3:F2}m3 [/bellowspump]");
    }

    public bool HandleMithrilBellowsPumpCommand(string[] args)
    {
        if (args.Length == 0) return false;
        string sub = args.Length > 1 ? args[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#8fd6ff]{BuildMithrilBellowsPumpsDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralBellowsPumpAnchor(_cameraController.HeroPosition.X + 3.5f, _cameraController.HeroPosition.Z + 3.5f)
                    : ResolveProceduralBellowsPumpAnchor(_shelterCenterPos.X + 12.5f, _shelterCenterPos.Z + 8.0f);
                float depth = args.Length >= 3 && float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedDepth)
                    ? parsedDepth
                    : 18.0f;
                float power = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedPower)
                    ? parsedPower
                    : 0.85f;
                _pendingBellowsPumpRequests.Enqueue(new BellowsPumpCommandRequest(
                    BellowsPumpCommandKind.Spawn,
                    0u,
                    p,
                    MithrilBellowsDriveMode.WaterwheelBeam,
                    MithrilBellowsSealGrade.MithrilGasketed,
                    depth,
                    power));
                _commandChat?.AddLogMessage($"[color=#8fd6ff]Queued mithril bellows pump erection (shaftDepth={depth:F1}m, power={power:P0}).[/color]");
                return true;
            }

            case "mode":
            {
                uint pid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedBellowsPumpId;
                MithrilBellowsDriveMode mode = args.Length >= 4 ? ParseBellowsDriveMode(args[3]) : MithrilBellowsDriveMode.WaterwheelBeam;
                _pendingBellowsPumpRequests.Enqueue(new BellowsPumpCommandRequest(
                    BellowsPumpCommandKind.SetMode, pid, SVector3.Zero, mode, MithrilBellowsSealGrade.MithrilGasketed, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#8fd6ff]Queued drive mode {mode} on bellows pump #{pid}.[/color]");
                return true;
            }

            case "power":
            {
                uint pid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedBellowsPumpId;
                float power = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedPower)
                    ? parsedPower
                    : 0.90f;
                _pendingBellowsPumpRequests.Enqueue(new BellowsPumpCommandRequest(
                    BellowsPumpCommandKind.SetPower, pid, SVector3.Zero, MithrilBellowsDriveMode.WaterwheelBeam, MithrilBellowsSealGrade.MithrilGasketed, power, 0.0f));
                _commandChat?.AddLogMessage($"[color=#8fd6ff]Queued drive power ({power:P0}) on bellows pump #{pid}.[/color]");
                return true;
            }

            case "counterweight":
            {
                uint pid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedBellowsPumpId;
                float massKg = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedMass)
                    ? parsedMass
                    : 950.0f;
                _pendingBellowsPumpRequests.Enqueue(new BellowsPumpCommandRequest(
                    BellowsPumpCommandKind.SetCounterweight, pid, SVector3.Zero, MithrilBellowsDriveMode.WaterwheelBeam, MithrilBellowsSealGrade.MithrilGasketed, massKg, 0.0f));
                _commandChat?.AddLogMessage($"[color=#d8c89e]Queued walking-beam counterweight ({massKg:F0}kg) on bellows pump #{pid}.[/color]");
                return true;
            }

            case "depth":
            {
                uint pid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedBellowsPumpId;
                float depthM = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedDepth)
                    ? parsedDepth
                    : 24.0f;
                _pendingBellowsPumpRequests.Enqueue(new BellowsPumpCommandRequest(
                    BellowsPumpCommandKind.SetDepth, pid, SVector3.Zero, MithrilBellowsDriveMode.WaterwheelBeam, MithrilBellowsSealGrade.MithrilGasketed, depthM, 0.0f));
                _commandChat?.AddLogMessage($"[color=#8fd6ff]Queued sump shaft depth ({depthM:F1}m) on bellows pump #{pid}.[/color]");
                return true;
            }

            case "air":
            {
                uint pid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedBellowsPumpId;
                float prechargeKPa = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedAir)
                    ? parsedAir
                    : 280.0f;
                _pendingBellowsPumpRequests.Enqueue(new BellowsPumpCommandRequest(
                    BellowsPumpCommandKind.ReinflateAir, pid, SVector3.Zero, MithrilBellowsDriveMode.WaterwheelBeam, MithrilBellowsSealGrade.MithrilGasketed, prechargeKPa, 0.0f));
                _commandChat?.AddLogMessage($"[color=#a6f0ff]Queued air-vessel precharge ({prechargeKPa:F0}kPa) on bellows pump #{pid}.[/color]");
                return true;
            }

            case "scour":
            {
                uint pid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedBellowsPumpId;
                _pendingBellowsPumpRequests.Enqueue(new BellowsPumpCommandRequest(
                    BellowsPumpCommandKind.ScourFlush, pid, SVector3.Zero, MithrilBellowsDriveMode.SiltScourFlush, MithrilBellowsSealGrade.MithrilGasketed, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#e8d29e]Queued sump-silt scour-flush on bellows pump #{pid}.[/color]");
                return true;
            }

            case "seal":
            {
                uint pid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedBellowsPumpId;
                MithrilBellowsSealGrade grade = args.Length >= 4 ? ParseBellowsSealGrade(args[3]) : MithrilBellowsSealGrade.MithrilGasketed;
                _pendingBellowsPumpRequests.Enqueue(new BellowsPumpCommandRequest(
                    BellowsPumpCommandKind.SetSealGrade, pid, SVector3.Zero, MithrilBellowsDriveMode.WaterwheelBeam, grade, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#a6f0ff]Queued leather/mithril seal grade {grade} on bellows pump #{pid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedBellowsPumpId;
                _inspectedBellowsPumpId = targetId;
                MithrilBellowsPumpSnapshot snap = LatestMithrilBellowsPumpSnapshot;
                if (TryFindBellowsPumpInSnapshot(snap, targetId, out MithrilBellowsPumpNode pump))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#8fd6ff]Mithril Bellows Pump #{pump.PumpId} [{pump.OperationalState} | {pump.DriveMode}] " +
                        $"Head={pump.StaticHeadMeters:F1}m ({pump.StaticHeadKPa:F0}kPa / Cap {pump.MaxHeadCapacityKPa:F0}kPa) | " +
                        $"Flow={pump.SmoothedDischargeFlowLps:F1}L/s (Raw {pump.InstantPulseFlowLps:F1}L/s, Eff {pump.VolumetricEfficiency01:P0}) | " +
                        $"AirVessel={pump.AirVesselPressureKPa:F0}kPa (Pre {pump.AirVesselPrechargeKPa:F0}kPa, Damp {pump.SurgeDampingRatio01:P0}, Hammer {pump.WaterHammerIndex01:P0}) | " +
                        $"SiltFoul={pump.SumpSiltFouling01:P0} | ClackLeak={pump.ClackLeakage01:P0} | Dewatered={pump.TotalWaterDewateredM3:F2}m3[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Mithril bellows pump #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingBellowsPumpRequests.Enqueue(new BellowsPumpCommandRequest(
                    BellowsPumpCommandKind.Reset, 0u, SVector3.Zero, MithrilBellowsDriveMode.Dormant, MithrilBellowsSealGrade.OiledOxHide, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued mithril bellows pumps reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /bellowspump [status|spawn [depthM] [power01]|mode [id] [waterwheel|runic|runaway|scour|dormant]|power [id] [0..1]|counterweight [id] [kg]|depth [id] [m]|air [id] [kPa]|scour [id]|seal [id] [ox|wyrm|mithril|rune]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindBellowsPumpInSnapshot(
        MithrilBellowsPumpSnapshot snap,
        uint pumpId,
        out MithrilBellowsPumpNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.PumpCount, snap.Pumps.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Pumps[i].IsActive != 0 && snap.Pumps[i].PumpId == pumpId)
                {
                    found = snap.Pumps[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyBellowsPumpCommandLocked(BellowsPumpCommandRequest req)
    {
        if (_bellowsPumpEngine == null) return;
        switch (req.Kind)
        {
            case BellowsPumpCommandKind.Spawn:
            {
                uint id = _bellowsPumpEngine.RegisterPump(
                    req.Position,
                    facingYawRad: -0.35f,
                    shaftDepthMeters: req.FloatA,
                    drivePower01: req.FloatB,
                    counterweightMassKg: 760.0f,
                    airPrechargeKPa: 260.0f,
                    sealGrade: req.SealGrade,
                    driveMode: req.DriveMode);
                if (id != 0u) _inspectedBellowsPumpId = id;
                break;
            }
            case BellowsPumpCommandKind.SetMode:
                _bellowsPumpEngine.SetDriveMode(req.PumpId, req.DriveMode);
                break;
            case BellowsPumpCommandKind.SetPower:
                _bellowsPumpEngine.SetDrivePower(req.PumpId, req.FloatA);
                break;
            case BellowsPumpCommandKind.SetCounterweight:
                _bellowsPumpEngine.SetCounterweightMass(req.PumpId, req.FloatA);
                break;
            case BellowsPumpCommandKind.SetDepth:
                _bellowsPumpEngine.SetDischargeElevation(req.PumpId, req.FloatA);
                break;
            case BellowsPumpCommandKind.ReinflateAir:
                _bellowsPumpEngine.ReinflateAirVessel(req.PumpId, req.FloatA);
                break;
            case BellowsPumpCommandKind.ScourFlush:
                _bellowsPumpEngine.ScourFlushPump(req.PumpId);
                break;
            case BellowsPumpCommandKind.SetSealGrade:
                _bellowsPumpEngine.SetSealGrade(req.PumpId, req.SealGrade);
                break;
            case BellowsPumpCommandKind.Reset:
                _bellowsPumpEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralBellowsPumpAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private static MithrilBellowsDriveMode ParseBellowsDriveMode(string token) => token.ToLowerInvariant() switch
    {
        "runic" or "counterweight" => MithrilBellowsDriveMode.RunicCounterweight,
        "runaway" or "surge" => MithrilBellowsDriveMode.RunawaySurge,
        "scour" or "flush" => MithrilBellowsDriveMode.SiltScourFlush,
        "dormant" or "off" => MithrilBellowsDriveMode.Dormant,
        _ => MithrilBellowsDriveMode.WaterwheelBeam
    };

    private static MithrilBellowsSealGrade ParseBellowsSealGrade(string token) => token.ToLowerInvariant() switch
    {
        "ox" or "oxhide" => MithrilBellowsSealGrade.OiledOxHide,
        "wyrm" or "wyrmhide" => MithrilBellowsSealGrade.TallowWyrmHide,
        "rune" or "runebound" or "vellum" => MithrilBellowsSealGrade.RuneBoundVellum,
        _ => MithrilBellowsSealGrade.MithrilGasketed
    };
}
