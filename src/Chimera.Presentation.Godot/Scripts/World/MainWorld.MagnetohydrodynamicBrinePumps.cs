using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CoreMhdSnapshotFrame = Chimera.Core.Physics.MagnetohydrodynamicPumpSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="MagnetohydrodynamicBrinePumpEngine"/>.
/// Publishes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted
/// micro-voxel electrode pedestals via <see cref="VoxelToolMeshBuilder"/> plus procedural CW-wound
/// toroidal magnet yoke and octagonal brine duct <see cref="ArrayMesh"/> assemblies (strict
/// <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-pump <see cref="Label3D"/> Lorentz/Hartmann/gas telemetry, and handles
/// <c>/mhdpump [status|place|inspect|field|current|salinity|bleed|toggle|autobleed]</c>.
/// </summary>
public partial class MainWorld
{
    private enum MhdPumpCommandKind : byte
    {
        Place = 0,
        SetFieldT = 1,
        SetCurrentAm2 = 2,
        SetSalinity = 3,
        BleedGas = 4,
        ToggleEnergized = 5,
        SetAutoBleed = 6
    }

    private readonly record struct MhdPumpCommandRequest(
        MhdPumpCommandKind Kind,
        uint PumpId,
        SVector3 Position,
        SVector3 FlowDirection,
        float FloatValue,
        bool HasExplicitPosition,
        bool BoolFlag);

    private readonly object _mhdBrinePumpLock = new();
    private MagnetohydrodynamicBrinePumpEngine? _mhdBrinePumpEngine;
    private DoubleBufferedSnapshot<MagnetohydrodynamicPumpSnapshotBuffer>? _mhdBrinePumpSnapshotBuffer;
    private readonly ConcurrentQueue<MhdPumpCommandRequest> _pendingMhdPumpRequests = new();
    private bool _mhdBrinePumpsInitialized;

    private Node3D? _mhdPumpsRoot;
    private ArrayMesh? _mhdPedestalMesh;
    private ArrayMesh? _mhdToroidalYokeMesh;
    private ArrayMesh? _mhdBrineDuctMesh;
    private ArrayMesh? _mhdBrineStreamCoreMesh;

    private StandardMaterial3D? _mhdMatPumping;
    private StandardMaterial3D? _mhdMatIdle;
    private StandardMaterial3D? _mhdMatGasWarning;
    private StandardMaterial3D? _mhdMatThermalOverload;
    private StandardMaterial3D? _mhdMatYokeCopper;
    private StandardMaterial3D? _mhdMatBrineStream;

    private readonly Node3D?[] _mhdPumpRoots = new Node3D?[MagnetohydrodynamicBrinePumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _mhdPedestalMeshes = new MeshInstance3D?[MagnetohydrodynamicBrinePumpEngine.MaxPumps];
    private readonly Node3D?[] _mhdDuctAxes = new Node3D?[MagnetohydrodynamicBrinePumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _mhdYokeMeshes = new MeshInstance3D?[MagnetohydrodynamicBrinePumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _mhdDuctMeshes = new MeshInstance3D?[MagnetohydrodynamicBrinePumpEngine.MaxPumps];
    private readonly MeshInstance3D?[] _mhdStreamMeshes = new MeshInstance3D?[MagnetohydrodynamicBrinePumpEngine.MaxPumps];
    private readonly Label3D?[] _mhdPumpLabels = new Label3D?[MagnetohydrodynamicBrinePumpEngine.MaxPumps];
    private readonly MagnetohydrodynamicPumpStatus[] _lastRenderedMhdStatus = new MagnetohydrodynamicPumpStatus[MagnetohydrodynamicBrinePumpEngine.MaxPumps];
    private ulong _lastMhdLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free double-buffered snapshot exchange container for MHD brine pumps.</summary>
    public DoubleBufferedSnapshot<MagnetohydrodynamicPumpSnapshotBuffer>? MhdBrinePumpSnapshotBuffer =>
        _mhdBrinePumpSnapshotBuffer;

    /// <summary>Latest lock-free double-buffered snapshot of the MHD brine pump network.</summary>
    public MagnetohydrodynamicPumpSnapshotBuffer? LatestMhdBrinePumpSnapshot =>
        _mhdBrinePumpSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook for <c>MainWorld.Startup.cs</c>: initializes a paired MHD brine pump station
    /// on procedural terrain and publishes the baseline double-buffered snapshot.
    /// </summary>
    public void InitMagnetohydrodynamicBrinePumps()
    {
        SVector3 anchorA = ResolveProceduralMhdPumpAnchor(_shelterCenterPos.X + 8.0f, _shelterCenterPos.Z + 12.0f);
        SVector3 anchorB = ResolveProceduralMhdPumpAnchor(_shelterCenterPos.X + 14.0f, _shelterCenterPos.Z + 12.0f);

        lock (_mhdBrinePumpLock)
        {
            _mhdBrinePumpEngine ??= new MagnetohydrodynamicBrinePumpEngine();
            _mhdBrinePumpEngine.Reset();
            _mhdBrinePumpEngine.AttachFluxBus(_causalFluxBus);

            _mhdBrinePumpEngine.RegisterPump(
                anchorA,
                new SVector3(1.0f, 0.0f, 0.0f),
                magneticFieldT: MagnetohydrodynamicBrinePumpEngine.DefaultMagneticFieldT,
                currentDensityAm2: MagnetohydrodynamicBrinePumpEngine.DefaultCurrentDensityAm2,
                salinityMassFraction: 0.20f);

            _mhdBrinePumpEngine.RegisterPump(
                anchorB,
                new SVector3(0.0f, 0.0f, 1.0f),
                magneticFieldT: 8.0f,
                currentDensityAm2: 11000.0f,
                salinityMassFraction: 0.24f);

            _mhdBrinePumpEngine.Step(
                0UL,
                _voxelWorld,
                fluxBus: _causalFluxBus,
                pressurizedHydrology: _pressurizedHydrologyEngine,
                hydrologyOffsetX: _pressurizedOffsetX,
                hydrologyOffsetY: _pressurizedOffsetY,
                hydrologyOffsetZ: _pressurizedOffsetZ);

            _mhdBrinePumpSnapshotBuffer = _mhdBrinePumpEngine.SnapshotBuffer;
            _mhdBrinePumpsInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureMhdBrinePumpVisuals();
        }
        else if (IsInsideTree())
        {
            Callable.From(EnsureMhdBrinePumpVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60 Hz simulation worker hook for <c>MainWorld.SimulationWorker.cs</c>:
    /// drains queued commands, steps <see cref="MagnetohydrodynamicBrinePumpEngine"/> against
    /// <see cref="VoxelWorld"/>, <see cref="DfPressurizedHydrologyEngine"/>, and <see cref="CausalFluxBus"/>,
    /// and publishes an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public void StepMagnetohydrodynamicBrinePumps(ulong microTick)
    {
        lock (_mhdBrinePumpLock)
        {
            if (!_mhdBrinePumpsInitialized || _mhdBrinePumpEngine == null || _mhdBrinePumpSnapshotBuffer == null)
            {
                InitMagnetohydrodynamicBrinePumps();
            }

            MagnetohydrodynamicBrinePumpEngine engine = _mhdBrinePumpEngine!;
            DrainMhdPumpCommandsLocked(engine);
            engine.Step(
                microTick,
                _voxelWorld,
                fluxBus: _causalFluxBus,
                pressurizedHydrology: _pressurizedHydrologyEngine,
                hydrologyOffsetX: _pressurizedOffsetX,
                hydrologyOffsetY: _pressurizedOffsetY,
                hydrologyOffsetZ: _pressurizedOffsetZ);
            _mhdBrinePumpSnapshotBuffer = engine.SnapshotBuffer;
        }
    }

    /// <summary>
    /// Main-thread render hook for <c>MainWorld.Process.cs</c>: updates sculpted micro-voxel pedestals,
    /// CW-wound toroidal magnet yokes, octagonal brine ducts, dynamic brine stream cores, and
    /// <see cref="Label3D"/> Lorentz/Hartmann/gas telemetry.
    /// </summary>
    public void RenderMagnetohydrodynamicBrinePumps()
    {
        MagnetohydrodynamicPumpSnapshotBuffer? snap = _mhdBrinePumpSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized)
        {
            return;
        }

        EnsureMhdBrinePumpVisuals();
        if (_mhdPumpsRoot == null)
        {
            return;
        }

        bool anyActive = snap.PumpCount > 0 && !_isPaused;
        _mhdPumpsRoot.Visible = anyActive;
        if (!anyActive)
        {
            return;
        }

        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastMhdLabelRefreshTick != labelBucket;
        if (refreshLabels)
        {
            _lastMhdLabelRefreshTick = labelBucket;
        }

        int count = Math.Min(snap.PumpCount, MagnetohydrodynamicBrinePumpEngine.MaxPumps);
        for (int i = 0; i < count; i++)
        {
            ref readonly MagnetohydrodynamicPumpNode pump = ref snap.Nodes[i];
            Node3D? pumpRoot = _mhdPumpRoots[i];
            MeshInstance3D? pedestalMesh = _mhdPedestalMeshes[i];
            Node3D? ductAxis = _mhdDuctAxes[i];
            MeshInstance3D? yokeMesh = _mhdYokeMeshes[i];
            MeshInstance3D? ductMesh = _mhdDuctMeshes[i];
            MeshInstance3D? streamMesh = _mhdStreamMeshes[i];
            Label3D? label = _mhdPumpLabels[i];

            if (pumpRoot == null || pedestalMesh == null || ductAxis == null ||
                yokeMesh == null || ductMesh == null || streamMesh == null || label == null)
            {
                continue;
            }

            if (pump.IsActive == 0)
            {
                pumpRoot.Visible = false;
                continue;
            }

            pumpRoot.Visible = true;
            pumpRoot.Position = new GVector3(pump.Position.X, pump.Position.Y, pump.Position.Z);

            // Orient the toroidal yoke & brine duct along FlowDirection (-Z local axis aligns with FlowDirection)
            GVector3 flowDir = new(pump.FlowDirection.X, pump.FlowDirection.Y, pump.FlowDirection.Z);
            if (flowDir.LengthSquared() < 1e-6f)
            {
                flowDir = GVector3.Right;
            }
            else
            {
                flowDir = flowDir.Normalized();
            }

            GVector3 zAxis = -flowDir;
            GVector3 upHint = MathF.Abs(flowDir.Y) > 0.94f ? GVector3.Forward : GVector3.Up;
            GVector3 xAxis = upHint.Cross(zAxis).Normalized();
            GVector3 yAxis = zAxis.Cross(xAxis).Normalized();

            ductAxis.Position = new GVector3(0.0f, 0.72f, 0.0f);
            ductAxis.Basis = new Basis(xAxis, yAxis, zAxis);

            StandardMaterial3D stateMat = ResolveMhdMaterialForStatus(pump.Status);
            pedestalMesh.MaterialOverride = stateMat;
            ductMesh.MaterialOverride = stateMat;
            yokeMesh.MaterialOverride = pump.Status == MagnetohydrodynamicPumpStatus.ThermalOverload
                ? _mhdMatThermalOverload
                : _mhdMatYokeCopper;

            bool flowing = pump.Status == MagnetohydrodynamicPumpStatus.Pumping && pump.FlowVelocityMps > 0.05f;
            streamMesh.Visible = flowing;
            if (flowing)
            {
                float pulse = 0.85f + (0.20f * MathF.Sin((snap.Summary.MicroTickIndex * 0.14f) + i));
                float radiusScale = Math.Clamp((0.55f + (pump.FlowVelocityMps * 0.08f)) * pulse, 0.50f, 1.35f);
                streamMesh.Scale = new GVector3(radiusScale, radiusScale, 1.0f);
            }

            bool statusChanged = _lastRenderedMhdStatus[i] != pump.Status;
            _lastRenderedMhdStatus[i] = pump.Status;

            if (refreshLabels || statusChanged)
            {
                UpdateMhdPumpTelemetryLabel(label, in pump);
            }
        }

        for (int i = count; i < MagnetohydrodynamicBrinePumpEngine.MaxPumps; i++)
        {
            if (_mhdPumpRoots[i] != null)
            {
                _mhdPumpRoots[i]!.Visible = false;
            }
        }
    }

    /// <summary>
    /// F3 debug overlay line helper for <c>MainWorld.Process.DebugOverlay.cs</c>.
    /// </summary>
    public string GetMagnetohydrodynamicBrinePumpsDebugLine()
    {
        MagnetohydrodynamicPumpSnapshotBuffer? snap = LatestMhdBrinePumpSnapshot;
        if (snap == null || !snap.Initialized)
        {
            return "MHD Brine Pumps: Offline";
        }

        CoreMhdSnapshotFrame s = snap.Summary;
        float meanC = SimulationConstants.KelvinToCelsius(s.MeanBrineTempK);

        return string.Format(
            CultureInfo.InvariantCulture,
            "MHD Brine Pumps: Units={0} (Pump={1}, GasWarn={2}, Overload={3}) | Flow={4:F2} kg/s | Head={5:F1} kPa (Max={6:F1}) | sigma={7:F1} S/m | HaMax={8:F1} | N={9:F2} | Joule={10:F2} kW | GasBled={11:F2} mol | T={12:F1}°C [/mhdpump]",
            s.ActivePumpCount,
            s.PumpingCount,
            s.GasWarningCount,
            s.ThermalOverloadCount,
            s.TotalMassFlowKgPerSec,
            s.MeanPressureHeadKpa,
            s.MaxPressureHeadKpa,
            s.MeanConductivitySm,
            s.MaxHartmannNumber,
            s.MeanStuartNumber,
            s.TotalJouleHeatingKw,
            s.TotalGasBledMol,
            meanC);
    }

    /// <summary>
    /// Handles <c>/mhdpump [status|place|inspect|field|current|salinity|bleed|toggle|autobleed]</c>
    /// Command Chat directives for <c>MainWorld.Commands.cs</c>.
    /// </summary>
    public bool HandleMagnetohydrodynamicBrinePumpsCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0)
        {
            return false;
        }

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/mhdpump" && verb != "mhdpump")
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
                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                    hasCoords = true;
                }

                float yaw = _cameraController?.HeroYaw ?? 0.0f;
                SVector3 forward = new(-MathF.Sin(yaw), 0.0f, -MathF.Cos(yaw));
                if (forward.LengthSquared() < 1e-4f) forward = SVector3.UnitX;
                forward = SVector3.Normalize(forward);
                SVector3 flowDir = new(-forward.Z, 0.0f, forward.X);

                _pendingMhdPumpRequests.Enqueue(new MhdPumpCommandRequest(
                    MhdPumpCommandKind.Place,
                    PumpId: 0u,
                    Position: targetPos,
                    FlowDirection: flowDir,
                    FloatValue: 0.0f,
                    HasExplicitPosition: hasCoords,
                    BoolFlag: true));

                _commandChat?.AddLogMessage("[color=#26c6da]⚡ MHD Brine Pump:[/color] Toroidal Lorentz pump placement queued.");
                TriggerAlertBanner("⚡ MHD Brine Pump Queued", 2.0f, new GColor(0.18f, 0.82f, 0.94f));
                return true;
            }

            case "field":
            {
                if (parts.Length < 3)
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /mhdpump field <tesla> OR /mhdpump field <id> <tesla>");
                    return true;
                }

                uint pumpId = 0u;
                float tesla;
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out tesla))
                {
                    pumpId = parsedId;
                }
                else if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out tesla))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /mhdpump field <tesla> OR /mhdpump field <id> <tesla>");
                    return true;
                }

                if (!float.IsFinite(tesla))
                {
                    return true;
                }

                _pendingMhdPumpRequests.Enqueue(new MhdPumpCommandRequest(
                    MhdPumpCommandKind.SetFieldT,
                    PumpId: pumpId,
                    Position: default,
                    FlowDirection: default,
                    FloatValue: tesla,
                    HasExplicitPosition: false,
                    BoolFlag: false));

                _commandChat?.AddLogMessage(pumpId > 0u
                    ? $"[color=#26c6da]🧲 MHD Pump #{pumpId}:[/color] Toroidal B-field target set to {tesla:F2} T."
                    : $"[color=#26c6da]🧲 MHD Brine Pumps:[/color] Global toroidal B-field set to {tesla:F2} T.");
                return true;
            }

            case "current":
            {
                if (parts.Length < 3)
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /mhdpump current <A_per_m2> OR /mhdpump current <id> <A_per_m2>");
                    return true;
                }

                uint pumpId = 0u;
                float currentAm2;
                if (parts.Length >= 4 &&
                    uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out currentAm2))
                {
                    pumpId = parsedId;
                }
                else if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out currentAm2))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /mhdpump current <A_per_m2>");
                    return true;
                }

                if (!float.IsFinite(currentAm2))
                {
                    return true;
                }

                _pendingMhdPumpRequests.Enqueue(new MhdPumpCommandRequest(
                    MhdPumpCommandKind.SetCurrentAm2,
                    PumpId: pumpId,
                    Position: default,
                    FlowDirection: default,
                    FloatValue: currentAm2,
                    HasExplicitPosition: false,
                    BoolFlag: false));

                _commandChat?.AddLogMessage(pumpId > 0u
                    ? $"[color=#26c6da]⚡ MHD Pump #{pumpId}:[/color] Electrode current density J0 set to {currentAm2:F0} A/m²."
                    : $"[color=#26c6da]⚡ MHD Brine Pumps:[/color] Global electrode current density J0 set to {currentAm2:F0} A/m².");
                return true;
            }

            case "salinity":
            {
                if (parts.Length < 3 ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float salinity) ||
                    !float.IsFinite(salinity))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /mhdpump salinity <0.0..0.30>");
                    return true;
                }

                _pendingMhdPumpRequests.Enqueue(new MhdPumpCommandRequest(
                    MhdPumpCommandKind.SetSalinity,
                    PumpId: 0u,
                    Position: default,
                    FlowDirection: default,
                    FloatValue: salinity,
                    HasExplicitPosition: false,
                    BoolFlag: false));

                _commandChat?.AddLogMessage($"[color=#26c6da]🧂 MHD Brine Pumps:[/color] Brine salinity set to {Math.Clamp(salinity, 0.0f, MagnetohydrodynamicBrinePumpEngine.MaxSalinityMassFraction):P1}.");
                return true;
            }

            case "bleed":
            {
                uint pumpId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    pumpId = parsedId;
                }

                _pendingMhdPumpRequests.Enqueue(new MhdPumpCommandRequest(
                    MhdPumpCommandKind.BleedGas,
                    PumpId: pumpId,
                    Position: default,
                    FlowDirection: default,
                    FloatValue: 0.0f,
                    HasExplicitPosition: false,
                    BoolFlag: false));

                _commandChat?.AddLogMessage(pumpId > 0u
                    ? $"[color=#80deea]💨 MHD Pump #{pumpId}:[/color] Cl2/H2 electrolysis gas bleed & thermal reset queued."
                    : "[color=#80deea]💨 MHD Brine Pumps:[/color] Full-array Cl2/H2 electrolysis gas bleed queued.");
                return true;
            }

            case "toggle":
            {
                uint pumpId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    pumpId = parsedId;
                }

                _pendingMhdPumpRequests.Enqueue(new MhdPumpCommandRequest(
                    MhdPumpCommandKind.ToggleEnergized,
                    PumpId: pumpId,
                    Position: default,
                    FlowDirection: default,
                    FloatValue: 0.0f,
                    HasExplicitPosition: false,
                    BoolFlag: false));

                _commandChat?.AddLogMessage(pumpId > 0u
                    ? $"[color=#26c6da]⚡ MHD Pump #{pumpId}:[/color] Coil/electrode power toggle queued."
                    : "[color=#26c6da]⚡ MHD Brine Pumps:[/color] Global coil/electrode power toggle queued.");
                return true;
            }

            case "autobleed":
            {
                if (parts.Length < 3)
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /mhdpump autobleed <on|off> [id]");
                    return true;
                }

                bool enable = parts[2].Equals("on", StringComparison.OrdinalIgnoreCase) || parts[2].Equals("true", StringComparison.OrdinalIgnoreCase);
                uint pumpId = 0u;
                if (parts.Length >= 4 && uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    pumpId = parsedId;
                }

                _pendingMhdPumpRequests.Enqueue(new MhdPumpCommandRequest(
                    MhdPumpCommandKind.SetAutoBleed,
                    PumpId: pumpId,
                    Position: default,
                    FlowDirection: default,
                    FloatValue: 0.0f,
                    HasExplicitPosition: false,
                    BoolFlag: enable));

                _commandChat?.AddLogMessage($"[color=#80deea]💨 MHD Brine Pumps:[/color] Auto gas bleed {(enable ? "ENABLED" : "DISABLED")}.");
                return true;
            }

            case "inspect":
            {
                MagnetohydrodynamicPumpSnapshotBuffer? snap = LatestMhdBrinePumpSnapshot;
                if (snap == null || !snap.Initialized || snap.PumpCount == 0)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]⚡ MHD Brine Pumps:[/color] No active units to inspect.");
                    return true;
                }

                uint requestedId = 0u;
                bool hasId = parts.Length >= 3 &&
                             uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedId);

                MagnetohydrodynamicPumpNode inspected = default;
                bool found;
                if (hasId)
                {
                    found = TryFindMhdSnapshotNode(snap, requestedId, out inspected);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    found = TryFindNearestMhdSnapshotNode(snap, heroPos, out inspected);
                }

                if (!found)
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]⚡ MHD Pump #{requestedId}:[/color] Unit not found.");
                    return true;
                }

                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#26c6da]🔍 MHD Pump #{0} [{1}][/color] @ ({2:F1},{3:F1},{4:F1}) dir=({5:F2},{6:F2},{7:F2})\n" +
                    "  B={8:F2} T | J0={9:F0} A/m² | Jeff={10:F0} A/m² | Thrust={11:F1} N | Head={12:F2} kPa\n" +
                    "  Salinity={13:P1} | sigma={14:F2} S/m | Ha={15:F1} | Stuart N={16:F2}\n" +
                    "  Vel={17:F2} m/s | Flow={18:F2} kg/s | Joule={19:F2} kW ({20:F1}°C) | Gas={21:P0} (Bled={22:F2} mol)",
                    inspected.PumpId,
                    inspected.Status,
                    inspected.Position.X, inspected.Position.Y, inspected.Position.Z,
                    inspected.FlowDirection.X, inspected.FlowDirection.Y, inspected.FlowDirection.Z,
                    inspected.CoilMagneticFieldT, inspected.AppliedCurrentDensityAm2, inspected.EffectiveCurrentDensityAm2,
                    inspected.LorentzThrustN, inspected.PressureHeadKpa,
                    inspected.SalinityMassFraction, inspected.ElectricalConductivitySm,
                    inspected.HartmannNumber, inspected.StuartNumber,
                    inspected.FlowVelocityMps, inspected.MassFlowKgPerSec,
                    inspected.JouleHeatingKw, inspected.BrineTempC,
                    inspected.GasPocketFraction01, inspected.TotalGasBledMol));
                return true;
            }

            case "status":
            default:
            {
                MagnetohydrodynamicPumpSnapshotBuffer? snap = LatestMhdBrinePumpSnapshot;
                if (snap == null || !snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]⚡ MHD Brine Pumps:[/color] Not yet initialized.");
                    return true;
                }

                CoreMhdSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#26c6da]⚡ MHD Brine Pumps ({0} units | {1} pumping | {2} gas warn | {3} overload):[/color] " +
                    "Flow={4:F2} kg/s | Head={5:F1} kPa (Max={6:F1}) | sigma={7:F1} S/m | HaMax={8:F1} | N={9:F2} | Joule={10:F2} kW | Bled={11:F2} mol | T={12:F1}°C",
                    s.ActivePumpCount,
                    s.PumpingCount,
                    s.GasWarningCount,
                    s.ThermalOverloadCount,
                    s.TotalMassFlowKgPerSec,
                    s.MeanPressureHeadKpa,
                    s.MaxPressureHeadKpa,
                    s.MeanConductivitySm,
                    s.MaxHartmannNumber,
                    s.MeanStuartNumber,
                    s.TotalJouleHeatingKw,
                    s.TotalGasBledMol,
                    SimulationConstants.KelvinToCelsius(s.MeanBrineTempK)));

                int limit = Math.Min(snap.PumpCount, 8);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly MagnetohydrodynamicPumpNode n = ref snap.Nodes[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • #{0} [{1}] @ ({2:F1},{3:F1},{4:F1}): B={5:F1}T | Jeff={6:F0}A/m² | Head={7:F1}kPa | {8:F2}kg/s | Ha={9:F1} | Joule={10:F2}kW | Gas={11:P0}",
                        n.PumpId,
                        n.Status,
                        n.Position.X, n.Position.Y, n.Position.Z,
                        n.CoilMagneticFieldT,
                        n.EffectiveCurrentDensityAm2,
                        n.PressureHeadKpa,
                        n.MassFlowKgPerSec,
                        n.HartmannNumber,
                        n.JouleHeatingKw,
                        n.GasPocketFraction01));
                }

                return true;
            }
        }
    }

    private SVector3 ResolveProceduralMhdPumpAnchor(float targetX, float targetZ)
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

    private void DrainMhdPumpCommandsLocked(MagnetohydrodynamicBrinePumpEngine engine)
    {
        while (_pendingMhdPumpRequests.TryDequeue(out MhdPumpCommandRequest req))
        {
            switch (req.Kind)
            {
                case MhdPumpCommandKind.Place:
                {
                    SVector3 placePos;
                    SVector3 flowDir = req.FlowDirection;
                    if (req.HasExplicitPosition)
                    {
                        placePos = req.Position;
                    }
                    else
                    {
                        SVector3 heroPos;
                        lock (_heroInputLock)
                        {
                            heroPos = _heroKinematicBody.Position;
                        }

                        SVector3 perpForward = new(flowDir.Z, 0.0f, -flowDir.X);
                        if (perpForward.LengthSquared() < 1e-4f) perpForward = SVector3.UnitZ;
                        placePos = ResolveProceduralMhdPumpAnchor(heroPos.X + (perpForward.X * 2.5f), heroPos.Z + (perpForward.Z * 2.5f));
                    }

                    uint id = engine.RegisterPump(placePos, flowDir);
                    if (id > 0u && _voxelWorld != null)
                    {
                        int bx = (int)MathF.Floor(placePos.X);
                        int by = (int)MathF.Floor(placePos.Y);
                        int bz = (int)MathF.Floor(placePos.Z);
                        _voxelWorld.SetVoxel(bx, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.MetalCopper));
                        RequestRemesh(RemeshWriter.Construction);
                    }
                    break;
                }

                case MhdPumpCommandKind.SetFieldT:
                    if (req.PumpId > 0u) engine.SetPumpFieldT(req.PumpId, req.FloatValue);
                    else engine.SetAllPumpsFieldT(req.FloatValue);
                    break;

                case MhdPumpCommandKind.SetCurrentAm2:
                    if (req.PumpId > 0u) engine.SetPumpCurrentDensityAm2(req.PumpId, req.FloatValue);
                    else engine.SetAllPumpsCurrentDensityAm2(req.FloatValue);
                    break;

                case MhdPumpCommandKind.SetSalinity:
                    if (req.PumpId > 0u) engine.SetPumpSalinity(req.PumpId, req.FloatValue);
                    else engine.SetAllPumpsSalinity(req.FloatValue);
                    break;

                case MhdPumpCommandKind.BleedGas:
                    if (req.PumpId > 0u) engine.BleedGasAndResetFault(req.PumpId);
                    else engine.BleedAllGasAndResetFaults();
                    break;

                case MhdPumpCommandKind.ToggleEnergized:
                    if (req.PumpId > 0u)
                    {
                        if (engine.TryGetPump(req.PumpId, out MagnetohydrodynamicPumpNode node))
                        {
                            engine.SetPumpEnergized(req.PumpId, node.IsEnergized == 0);
                        }
                    }
                    else
                    {
                        ReadOnlySpan<MagnetohydrodynamicPumpNode> pumps = engine.Pumps;
                        for (int i = 0; i < pumps.Length; i++)
                        {
                            engine.SetPumpEnergized(pumps[i].PumpId, pumps[i].IsEnergized == 0);
                        }
                    }
                    break;

                case MhdPumpCommandKind.SetAutoBleed:
                    if (req.PumpId > 0u)
                    {
                        engine.SetPumpAutoBleed(req.PumpId, req.BoolFlag);
                    }
                    else
                    {
                        ReadOnlySpan<MagnetohydrodynamicPumpNode> pumps = engine.Pumps;
                        for (int i = 0; i < pumps.Length; i++)
                        {
                            engine.SetPumpAutoBleed(pumps[i].PumpId, req.BoolFlag);
                        }
                    }
                    break;
            }
        }
    }

    private StandardMaterial3D ResolveMhdMaterialForStatus(MagnetohydrodynamicPumpStatus status) =>
        status switch
        {
            MagnetohydrodynamicPumpStatus.ThermalOverload => _mhdMatThermalOverload!,
            MagnetohydrodynamicPumpStatus.GasBleedWarning => _mhdMatGasWarning!,
            MagnetohydrodynamicPumpStatus.Idle or MagnetohydrodynamicPumpStatus.CavitationOrDry => _mhdMatIdle!,
            _ => _mhdMatPumping!
        };

    private static void UpdateMhdPumpTelemetryLabel(Label3D label, in MagnetohydrodynamicPumpNode pump)
    {
        if (pump.Status == MagnetohydrodynamicPumpStatus.ThermalOverload)
        {
            label.Modulate = new GColor(1.0f, 0.28f, 0.22f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "MHD #{0} [THERMAL OVERLOAD]\n{1:F1}°C | B={2:F1}T | /mhdpump bleed {0}",
                pump.PumpId, pump.BrineTempC, pump.CoilMagneticFieldT);
            return;
        }

        if (pump.Status == MagnetohydrodynamicPumpStatus.GasBleedWarning)
        {
            label.Modulate = new GColor(0.95f, 0.90f, 0.25f);
            label.Text = string.Format(
                CultureInfo.InvariantCulture,
                "MHD #{0} [Cl2/H2 GAS LOCK {1:P0}]\n{2:F1} kPa | {3:F2} kg/s | /mhdpump bleed {0}",
                pump.PumpId, pump.GasPocketFraction01, pump.PressureHeadKpa, pump.MassFlowKgPerSec);
            return;
        }

        label.Modulate = pump.Status == MagnetohydrodynamicPumpStatus.Pumping
            ? new GColor(0.28f, 0.94f, 0.98f)
            : new GColor(0.72f, 0.78f, 0.84f);

        label.Text = string.Format(
            CultureInfo.InvariantCulture,
            "MHD #{0} [{1}] B={2:F1}T | J={3:F0}A/m²\n{4:F1} kPa | {5:F2} kg/s | Ha={6:F1} | N={7:F2} | Joule={8:F1}kW",
            pump.PumpId,
            pump.Status,
            pump.CoilMagneticFieldT,
            pump.EffectiveCurrentDensityAm2,
            pump.PressureHeadKpa,
            pump.MassFlowKgPerSec,
            pump.HartmannNumber,
            pump.StuartNumber,
            pump.JouleHeatingKw);
    }

    private static bool TryFindMhdSnapshotNode(MagnetohydrodynamicPumpSnapshotBuffer snap, uint pumpId, out MagnetohydrodynamicPumpNode pump)
    {
        int count = Math.Min(snap.PumpCount, MagnetohydrodynamicBrinePumpEngine.MaxPumps);
        for (int i = 0; i < count; i++)
        {
            if (snap.Nodes[i].PumpId == pumpId && snap.Nodes[i].IsActive != 0)
            {
                pump = snap.Nodes[i];
                return true;
            }
        }

        pump = default;
        return false;
    }

    private static bool TryFindNearestMhdSnapshotNode(MagnetohydrodynamicPumpSnapshotBuffer snap, SVector3 pos, out MagnetohydrodynamicPumpNode pump)
    {
        int count = Math.Min(snap.PumpCount, MagnetohydrodynamicBrinePumpEngine.MaxPumps);
        float bestDistSq = float.MaxValue;
        bool found = false;
        pump = default;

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
                pump = snap.Nodes[i];
                found = true;
            }
        }

        return found;
    }

    private void EnsureMhdBrinePumpVisuals()
    {
        if (_mhdPumpsRoot != null && IsInstanceValid(_mhdPumpsRoot))
        {
            return;
        }

        if (!IsInsideTree())
        {
            return;
        }

        _mhdPumpsRoot = new Node3D { Name = "MhdBrinePumpsRoot", Visible = false };
        AddChild(_mhdPumpsRoot);

        _mhdPedestalMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildMhdPedestalMicroVoxels());
        _mhdToroidalYokeMesh ??= BuildToroidalMagnetYokeArrayMesh(
            majorRadius: 0.48f,
            minorRadius: 0.13f,
            majorSegments: 20,
            minorSegments: 10);
        _mhdBrineDuctMesh ??= BuildBrineDuctArrayMesh(
            radius: 0.19f,
            halfLength: 0.92f,
            baseColor: new GColor(0.24f, 0.40f, 0.50f),
            highlightColor: new GColor(0.56f, 0.80f, 0.92f),
            shadowColor: new GColor(0.12f, 0.20f, 0.26f));
        _mhdBrineStreamCoreMesh ??= BuildBrineDuctArrayMesh(
            radius: 0.10f,
            halfLength: 0.96f,
            baseColor: new GColor(0.15f, 0.85f, 0.95f),
            highlightColor: new GColor(0.62f, 0.98f, 1.0f),
            shadowColor: new GColor(0.08f, 0.52f, 0.68f));

        _mhdMatPumping ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.10f, 0.72f, 0.88f),
            EmissionEnergyMultiplier = 0.30f,
            Metallic = 0.58f,
            Roughness = 0.32f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mhdMatIdle ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Metallic = 0.50f,
            Roughness = 0.45f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mhdMatGasWarning ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.92f, 0.84f, 0.18f),
            EmissionEnergyMultiplier = 0.75f,
            Metallic = 0.45f,
            Roughness = 0.35f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mhdMatThermalOverload ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.22f, 0.14f),
            EmissionEnergyMultiplier = 1.05f,
            Metallic = 0.40f,
            Roughness = 0.40f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mhdMatYokeCopper ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.85f, 0.46f, 0.14f),
            EmissionEnergyMultiplier = 0.22f,
            Metallic = 0.72f,
            Roughness = 0.28f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _mhdMatBrineStream ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = new GColor(0.22f, 0.92f, 0.98f),
            EmissionEnergyMultiplier = 0.85f,
            Metallic = 0.10f,
            Roughness = 0.18f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < MagnetohydrodynamicBrinePumpEngine.MaxPumps; i++)
        {
            var pumpRoot = new Node3D { Name = $"MhdPumpNode_{i}", Visible = false };
            var pedestal = new MeshInstance3D
            {
                Name = $"MhdPedestal_{i}",
                Mesh = _mhdPedestalMesh,
                MaterialOverride = _mhdMatPumping
            };

            var ductAxis = new Node3D { Name = $"MhdDuctAxis_{i}" };
            var yoke = new MeshInstance3D
            {
                Name = $"MhdToroidalYoke_{i}",
                Mesh = _mhdToroidalYokeMesh,
                MaterialOverride = _mhdMatYokeCopper
            };
            var duct = new MeshInstance3D
            {
                Name = $"MhdBrineDuct_{i}",
                Mesh = _mhdBrineDuctMesh,
                MaterialOverride = _mhdMatPumping
            };
            var stream = new MeshInstance3D
            {
                Name = $"MhdBrineStream_{i}",
                Mesh = _mhdBrineStreamCoreMesh,
                MaterialOverride = _mhdMatBrineStream,
                Visible = false
            };

            var label = new Label3D
            {
                Name = $"MhdTelemetry_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 1.95f, 0.0f),
                PixelSize = 0.0080f,
                FontSize = 22,
                OutlineSize = 5,
                NoDepthTest = false
            };

            ductAxis.AddChild(yoke);
            ductAxis.AddChild(duct);
            ductAxis.AddChild(stream);

            pumpRoot.AddChild(pedestal);
            pumpRoot.AddChild(ductAxis);
            pumpRoot.AddChild(label);
            _mhdPumpsRoot.AddChild(pumpRoot);

            _mhdPumpRoots[i] = pumpRoot;
            _mhdPedestalMeshes[i] = pedestal;
            _mhdDuctAxes[i] = ductAxis;
            _mhdYokeMeshes[i] = yoke;
            _mhdDuctMeshes[i] = duct;
            _mhdStreamMeshes[i] = stream;
            _mhdPumpLabels[i] = label;
        }
    }

    /// <summary>
    /// Builds a procedural toroidal magnet yoke <see cref="ArrayMesh"/> centered at the origin and
    /// encircling the Z brine duct axis, with alternating copper-coil / slate-iron hue-shifted bands
    /// and strict Godot 4 Clockwise (CW) front-facing polygon winding for <c>CullModeEnum.Back</c>.
    /// </summary>
    private static ArrayMesh BuildToroidalMagnetYokeArrayMesh(
        float majorRadius,
        float minorRadius,
        int majorSegments,
        int minorSegments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor copperHighlight = new(0.95f, 0.68f, 0.36f);
        GColor copperBase = new(0.76f, 0.45f, 0.18f);
        GColor ironBase = new(0.28f, 0.34f, 0.42f);
        GColor ironShadow = new(0.14f, 0.18f, 0.24f);

        for (int i = 0; i < majorSegments; i++)
        {
            float u0 = (i / (float)majorSegments) * MathF.Tau;
            float u1 = ((i + 1) / (float)majorSegments) * MathF.Tau;
            bool isCoilBand = (i % 2) == 0;

            float cu0 = MathF.Cos(u0);
            float su0 = MathF.Sin(u0);
            float cu1 = MathF.Cos(u1);
            float su1 = MathF.Sin(u1);

            for (int j = 0; j < minorSegments; j++)
            {
                float v0 = (j / (float)minorSegments) * MathF.Tau;
                float v1 = ((j + 1) / (float)minorSegments) * MathF.Tau;

                float cv0 = MathF.Cos(v0);
                float sv0 = MathF.Sin(v0);
                float cv1 = MathF.Cos(v1);
                float sv1 = MathF.Sin(v1);

                GVector3 n00 = new(cv0 * cu0, cv0 * su0, sv0);
                GVector3 n01 = new(cv1 * cu0, cv1 * su0, sv1);
                GVector3 n10 = new(cv0 * cu1, cv0 * su1, sv0);
                GVector3 n11 = new(cv1 * cu1, cv1 * su1, sv1);

                GVector3 p00 = new GVector3(majorRadius * cu0, majorRadius * su0, 0.0f) + (n00 * minorRadius);
                GVector3 p01 = new GVector3(majorRadius * cu0, majorRadius * su0, 0.0f) + (n01 * minorRadius);
                GVector3 p10 = new GVector3(majorRadius * cu1, majorRadius * su1, 0.0f) + (n10 * minorRadius);
                GVector3 p11 = new GVector3(majorRadius * cu1, majorRadius * su1, 0.0f) + (n11 * minorRadius);

                GVector3 avgN = (n00 + n01 + n10 + n11).Normalized();
                GColor baseCol = isCoilBand ? copperBase : ironBase;
                GColor col = avgN.Y > 0.35f
                    ? (isCoilBand ? copperHighlight : baseCol * 1.25f)
                    : (avgN.Y < -0.35f ? ironShadow : baseCol);

                // Strict Godot 4 CW front-facing winding: (p00, p01, p11) and (p00, p11, p10)
                // Cross(p01 - p00, p11 - p00) points inward (-n), so CullModeEnum.Back keeps exterior faces.
                st.SetNormal(n00);
                st.SetColor(col);
                st.AddVertex(p00);

                st.SetNormal(n01);
                st.SetColor(col);
                st.AddVertex(p01);

                st.SetNormal(n11);
                st.SetColor(col);
                st.AddVertex(p11);

                st.SetNormal(n00);
                st.SetColor(col);
                st.AddVertex(p00);

                st.SetNormal(n11);
                st.SetColor(col);
                st.AddVertex(p11);

                st.SetNormal(n10);
                st.SetColor(col);
                st.AddVertex(p10);
            }
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds an octagonal brine conduit <see cref="ArrayMesh"/> spanning <c>z = +halfLength</c> to
    /// <c>z = -halfLength</c> with strict Godot 4 Clockwise (CW) front-facing winding.
    /// </summary>
    private static ArrayMesh BuildBrineDuctArrayMesh(
        float radius,
        float halfLength,
        GColor baseColor,
        GColor highlightColor,
        GColor shadowColor)
    {
        const int Sides = 8;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float zNear = halfLength;
        float zFar = -halfLength;

        for (int s = 0; s < Sides; s++)
        {
            float a0 = (s / (float)Sides) * MathF.Tau;
            float a1 = ((s + 1) / (float)Sides) * MathF.Tau;
            float aMid = 0.5f * (a0 + a1);

            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            GVector3 normal = new(MathF.Cos(aMid), MathF.Sin(aMid), 0.0f);
            GColor faceColor = normal.Y > 0.35f
                ? highlightColor
                : (normal.Y < -0.35f ? shadowColor : baseColor);

            GVector3 p0 = new(c0 * radius, s0 * radius, zNear);
            GVector3 p1 = new(c0 * radius, s0 * radius, zFar);
            GVector3 p2 = new(c1 * radius, s1 * radius, zFar);
            GVector3 p3 = new(c1 * radius, s1 * radius, zNear);

            // Strict Godot 4 CW front-facing winding: (p0, p2, p1) and (p0, p3, p2)
            st.SetNormal(normal);
            st.SetColor(faceColor);
            st.AddVertex(p0);
            st.AddVertex(p2);
            st.AddVertex(p1);

            st.SetNormal(normal);
            st.SetColor(faceColor);
            st.AddVertex(p0);
            st.AddVertex(p3);
            st.AddVertex(p2);

            // Intake end cap (+Z normal, CW from +Z)
            st.SetNormal(GVector3.Back);
            st.SetColor(baseColor);
            st.AddVertex(new GVector3(0.0f, 0.0f, zNear));
            st.AddVertex(p3);
            st.AddVertex(p0);

            // Discharge end cap (-Z normal, CW from -Z)
            st.SetNormal(GVector3.Forward);
            st.SetColor(shadowColor);
            st.AddVertex(new GVector3(0.0f, 0.0f, zFar));
            st.AddVertex(p1);
            st.AddVertex(p2);
        }

        return st.Commit();
    }

    private static ToolMicroVoxel[] BuildMhdPedestalMicroVoxels() => new[]
    {
        new ToolMicroVoxel(new SVector3(0.0f, 0.10f, 0.0f), new SVector3(1.12f, 0.20f, 1.12f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockObsidian),
        new ToolMicroVoxel(new SVector3(0.0f, 0.28f, 0.0f), new SVector3(0.86f, 0.16f, 0.86f), VoxelToolModelGenerator.SteelBody, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(-0.32f, 0.56f, 0.0f), new SVector3(0.16f, 0.44f, 0.62f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.32f, 0.56f, 0.0f), new SVector3(0.16f, 0.44f, 0.62f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.0f, 0.42f, -0.36f), new SVector3(0.46f, 0.22f, 0.16f), 0xFF28B5D8u, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 0.42f, 0.36f), new SVector3(0.46f, 0.22f, 0.16f), 0xFF28B5D8u, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 1.24f, 0.0f), new SVector3(0.24f, 0.18f, 0.24f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalCopper)
    };
}
