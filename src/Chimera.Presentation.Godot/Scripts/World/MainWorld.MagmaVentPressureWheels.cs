using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Presentation.Godot.Voxel;
using CoreTurbineSnapshotFrame = Chimera.Core.Physics.MagmaVentPressureWheelSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="MagmaVentPressureWheelEngine"/>.
/// Couples Rankine-cycle geothermal turbines to <see cref="VoxelWorld"/> thermal/water/magma strata,
/// publishes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted micro-voxel
/// turbine housings and rotating impulse rotors via <see cref="VoxelToolMeshBuilder"/>
/// (strict CW <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh) with
/// <see cref="Label3D"/> kW/RPM telemetry, and handles <c>/ventwheel [status|place|reset|target &lt;rpm&gt;]</c>.
/// </summary>
public partial class MainWorld
{
    private enum TurbineCommandKind : byte { Place = 0, Reset = 1, SetTargetRpm = 2 }

    private readonly record struct TurbineCommandRequest(
        TurbineCommandKind Kind, uint TurbineId, SVector3 Position, float FloatValue, bool HasExplicitPosition);

    /// <summary>Reference-typed double-buffered snapshot wrapping <see cref="CoreTurbineSnapshotFrame"/>.</summary>
    public sealed class MagmaVentPressureWheelSnapshotFrame
    {
        public CoreTurbineSnapshotFrame Summary;
        public readonly MagmaVentPressureWheelUnit[] Units = new MagmaVentPressureWheelUnit[MagmaVentPressureWheelEngine.MaxTurbines];
        public int UnitCount;
        public float GovernorTargetRpm;
        public bool Initialized;
    }

    private readonly object _magmaVentPressureWheelLock = new();
    private MagmaVentPressureWheelEngine? _magmaVentPressureWheelEngine;
    private readonly MagmaVentPressureWheelSnapshotFrame[] _magmaVentPressureWheelSnapshotBuffers = { new(), new() };
    private DoubleBufferedSnapshot<MagmaVentPressureWheelSnapshotFrame>? _magmaVentPressureWheelSnapshotBuffer;
    private readonly ConcurrentQueue<TurbineCommandRequest> _pendingTurbineRequests = new();
    private int _magmaVentPressureWheelSnapshotBufIdx;
    private bool _magmaVentPressureWheelsInitialized;

    private Node3D? _magmaVentPressureWheelsRoot;
    private ArrayMesh? _turbineHousingMesh;
    private ArrayMesh? _turbineRotorMesh;
    private StandardMaterial3D? _turbineMatNominal;
    private StandardMaterial3D? _turbineMatTripped;
    private StandardMaterial3D? _turbineRotorMat;
    private readonly Node3D?[] _turbineUnitNodes = new Node3D?[MagmaVentPressureWheelEngine.MaxTurbines];
    private readonly MeshInstance3D?[] _turbineHousingMeshes = new MeshInstance3D?[MagmaVentPressureWheelEngine.MaxTurbines];
    private readonly MeshInstance3D?[] _turbineRotorNodes = new MeshInstance3D?[MagmaVentPressureWheelEngine.MaxTurbines];
    private readonly Label3D?[] _turbineTelemetryLabels = new Label3D?[MagmaVentPressureWheelEngine.MaxTurbines];
    private readonly float[] _turbineRotorAnglesRad = new float[MagmaVentPressureWheelEngine.MaxTurbines];
    private readonly bool[] _lastRenderedTripped = new bool[MagmaVentPressureWheelEngine.MaxTurbines];
    private ulong _lastTurbineLabelRefreshTick = ulong.MaxValue;

    /// <summary>Latest lock-free double-buffered snapshot of the geothermal steam turbine system.</summary>
    public MagmaVentPressureWheelSnapshotFrame LatestMagmaVentPressureWheelSnapshot =>
        _magmaVentPressureWheelSnapshotBuffer?.Current ?? _magmaVentPressureWheelSnapshotBuffers[0];

    /// <summary>Initializes <see cref="MagmaVentPressureWheelEngine"/> on procedural terrain and publishes baseline telemetry.</summary>
    public void InitMagmaVentPressureWheels()
    {
        SVector3 anchor = ResolveProceduralTurbineAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z - 10.0f);

        lock (_magmaVentPressureWheelLock)
        {
            _magmaVentPressureWheelEngine ??= new MagmaVentPressureWheelEngine();
            _magmaVentPressureWheelEngine.Clear();
            _magmaVentPressureWheelEngine.AttachFluxBus(_causalFluxBus);
            _magmaVentPressureWheelEngine.RegisterTurbine(anchor, 310.0f);
            _magmaVentPressureWheelEngine.Tick(0UL, _voxelWorld, fluxBus: _causalFluxBus);

            _magmaVentPressureWheelSnapshotBufIdx = 0;
            CopyTurbineEngineToFrame(_magmaVentPressureWheelEngine, _magmaVentPressureWheelSnapshotBuffers[0]);
            _magmaVentPressureWheelSnapshotBuffer ??= new DoubleBufferedSnapshot<MagmaVentPressureWheelSnapshotFrame>(_magmaVentPressureWheelSnapshotBuffers[0]);
            _magmaVentPressureWheelSnapshotBuffer.Publish(_magmaVentPressureWheelSnapshotBuffers[0]);
            _magmaVentPressureWheelsInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId) EnsureMagmaVentPressureWheelVisuals();
        else if (IsInsideTree()) Callable.From(EnsureMagmaVentPressureWheelVisuals).CallDeferred();
    }

    /// <summary>60 Hz simulation worker hook: drains queued commands, steps against <see cref="VoxelWorld"/>, and publishes snapshot.</summary>
    public void StepMagmaVentPressureWheels(ulong microTick)
    {
        lock (_magmaVentPressureWheelLock)
        {
            if (!_magmaVentPressureWheelsInitialized || _magmaVentPressureWheelEngine == null || _magmaVentPressureWheelSnapshotBuffer == null)
            {
                InitMagmaVentPressureWheels();
            }

            MagmaVentPressureWheelEngine engine = _magmaVentPressureWheelEngine!;
            DrainTurbineCommandRequestsLocked(engine);
            engine.Tick(microTick, _voxelWorld, fluxBus: _causalFluxBus);

            _magmaVentPressureWheelSnapshotBufIdx ^= 1;
            MagmaVentPressureWheelSnapshotFrame nextFrame = _magmaVentPressureWheelSnapshotBuffers[_magmaVentPressureWheelSnapshotBufIdx];
            CopyTurbineEngineToFrame(engine, nextFrame);
            _magmaVentPressureWheelSnapshotBuffer!.Publish(nextFrame);
        }
    }

    /// <summary>Main-thread render hook: updates sculpted micro-voxel housings, spinning rotors, and <see cref="Label3D"/> telemetry.</summary>
    public void RenderMagmaVentPressureWheels()
    {
        MagmaVentPressureWheelSnapshotFrame? snap = _magmaVentPressureWheelSnapshotBuffer?.Current;
        if (snap == null || !snap.Initialized) return;

        EnsureMagmaVentPressureWheelVisuals();
        if (_magmaVentPressureWheelsRoot == null) return;

        bool anyActive = snap.UnitCount > 0 && !_isPaused;
        _magmaVentPressureWheelsRoot.Visible = anyActive;
        if (!anyActive) return;

        float dt = Math.Clamp((float)GetProcessDeltaTime(), 0.0f, 0.05f);
        ulong labelBucket = snap.Summary.MicroTickIndex / 15UL;
        bool refreshLabels = _lastTurbineLabelRefreshTick != labelBucket;
        if (refreshLabels) _lastTurbineLabelRefreshTick = labelBucket;

        int count = Math.Min(snap.UnitCount, MagmaVentPressureWheelEngine.MaxTurbines);
        for (int i = 0; i < count; i++)
        {
            ref readonly MagmaVentPressureWheelUnit unit = ref snap.Units[i];
            Node3D? rootNode = _turbineUnitNodes[i];
            MeshInstance3D? housingMesh = _turbineHousingMeshes[i];
            MeshInstance3D? rotorNode = _turbineRotorNodes[i];
            Label3D? label = _turbineTelemetryLabels[i];
            if (rootNode == null || housingMesh == null || rotorNode == null || label == null) continue;

            if (!unit.IsActive) { rootNode.Visible = false; continue; }

            rootNode.Visible = true;
            rootNode.Position = new GVector3(unit.Position.X, unit.Position.Y, unit.Position.Z);

            float omega = unit.RotorRpm * (MathF.Tau / 60.0f);
            _turbineRotorAnglesRad[i] = (_turbineRotorAnglesRad[i] + (omega * dt)) % MathF.Tau;
            rotorNode.Rotation = new GVector3(0.0f, 0.0f, -_turbineRotorAnglesRad[i]);

            bool trippedChanged = _lastRenderedTripped[i] != unit.OverspeedTripped;
            _lastRenderedTripped[i] = unit.OverspeedTripped;
            housingMesh.MaterialOverride = unit.OverspeedTripped ? _turbineMatTripped : _turbineMatNominal;

            if (refreshLabels || trippedChanged)
            {
                if (unit.OverspeedTripped)
                {
                    label.Modulate = new GColor(1.0f, 0.34f, 0.28f);
                    label.Text = $"WHEEL #{unit.TurbineId} [OVERSPEED TRIP]\n{unit.RotorRpm:F0} spin | {unit.SteamPressureKpa:F0} kPa | RESET NEEDED";
                }
                else
                {
                    label.Modulate = new GColor(0.45f, 0.96f, 0.78f);
                    label.Text = $"WHEEL #{unit.TurbineId} | Force {unit.PowerOutputKw:F1}\n{unit.RotorRpm:F0} spin | {unit.SteamPressureKpa:F0} kPa | Drop {unit.EnthalpyDropKjKg:F0} | Gate {unit.GovernorValve01 * 100.0f:F0}%";
                }
            }
        }

        for (int i = count; i < MagmaVentPressureWheelEngine.MaxTurbines; i++)
        {
            if (_turbineUnitNodes[i] != null) _turbineUnitNodes[i]!.Visible = false;
        }
    }

    /// <summary>Handles <c>/ventwheel [status|place|reset|target &lt;rpm&gt;]</c> Command Chat directives.</summary>
    public bool HandleMagmaVentPressureWheelsCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        string verb = parts[0].ToLowerInvariant();
        if (verb != "/ventwheel" && verb != "ventwheel") return false;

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

                _pendingTurbineRequests.Enqueue(new TurbineCommandRequest(TurbineCommandKind.Place, 0u, targetPos, 0.0f, hasCoords));
                _commandChat?.AddLogMessage("[color=#80cbc4]⚙ Magma Vent Pressure Wheel:[/color] Placement queued on local strata.");
                TriggerAlertBanner("⚙ Magma Vent Pressure Wheel Queued", 2.0f, new GColor(0.35f, 0.90f, 0.80f));
                return true;
            }

            case "reset":
            {
                uint resetId = 0u;
                if (parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedId))
                {
                    resetId = parsedId;
                }

                _pendingTurbineRequests.Enqueue(new TurbineCommandRequest(TurbineCommandKind.Reset, resetId, default, 0.0f, false));
                _commandChat?.AddLogMessage(resetId > 0u
                    ? $"[color=#a5d6a7]↺ Pressure Wheel #{resetId}:[/color] Overspeed trip reset queued."
                    : "[color=#a5d6a7]↺ Pressure Wheels:[/color] Resetting all overspeed trips.");
                return true;
            }

            case "target":
            {
                if (parts.Length < 3 || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float rpm) || !float.IsFinite(rpm))
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /ventwheel target <spin>");
                    return true;
                }

                float clamped = Math.Clamp(rpm, MagmaVentPressureWheelEngine.MinGovernorTargetRpm, MagmaVentPressureWheelEngine.MaxGovernorTargetRpm);
                _pendingTurbineRequests.Enqueue(new TurbineCommandRequest(TurbineCommandKind.SetTargetRpm, 0u, default, clamped, false));
                _commandChat?.AddLogMessage($"[color=#80cbc4]⚙ Wheel Governor:[/color] Target speed set to {clamped:F0} spin.");
                return true;
            }

            case "status":
            default:
            {
                MagmaVentPressureWheelSnapshotFrame snap = LatestMagmaVentPressureWheelSnapshot;
                if (!snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#b0bec5]⚙ Magma Vent Pressure Wheels:[/color] Not yet initialized.");
                    return true;
                }

                CoreTurbineSnapshotFrame s = snap.Summary;
                _commandChat?.AddLogMessage(string.Format(
                    CultureInfo.InvariantCulture,
                    "[color=#80cbc4]⚙ Magma Vent Pressure Wheels ({0} active, Target={1:F0} spin):[/color] " +
                    "Total={2:F1} | PeakSpin={3:F0} | PeakP={4:F0} kPa | MeanCond={5:F1} K | Trips={6} | Voxels={7}",
                    s.ActiveTurbineCount, snap.GovernorTargetRpm, s.TotalPowerOutputKw, s.PeakRotorRpm,
                    s.PeakSteamPressureKpa, s.MeanCondenserTempK, s.OverspeedTripCount, s.CoupledVoxelsStepped));

                int limit = Math.Min(snap.UnitCount, 6);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly MagmaVentPressureWheelUnit u = ref snap.Units[i];
                    _commandChat?.AddLogMessage(string.Format(
                        CultureInfo.InvariantCulture,
                        "  • W#{0} @ ({1:F1},{2:F1},{3:F1}): {4:F1} | {5:F0} spin | {6:F0} kPa | Drop={7:F0} | Torque={8:F0} | Gate={9:F0}%{10}",
                        u.TurbineId, u.Position.X, u.Position.Y, u.Position.Z, u.PowerOutputKw, u.RotorRpm,
                        u.SteamPressureKpa, u.EnthalpyDropKjKg, u.ShaftTorqueNm, u.GovernorValve01 * 100.0f,
                        u.OverspeedTripped ? " [TRIPPED]" : string.Empty));
                }
                return true;
            }
        }
    }

    private SVector3 ResolveProceduralTurbineAnchor(float targetX, float targetZ)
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

    private void DrainTurbineCommandRequestsLocked(MagmaVentPressureWheelEngine engine)
    {
        while (_pendingTurbineRequests.TryDequeue(out TurbineCommandRequest req))
        {
            switch (req.Kind)
            {
                case TurbineCommandKind.Place:
                {
                    SVector3 placePos;
                    if (req.HasExplicitPosition) placePos = req.Position;
                    else
                    {
                        SVector3 heroPos;
                        lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                        placePos = ResolveProceduralTurbineAnchor(heroPos.X + 3.0f, heroPos.Z);
                    }

                    uint id = engine.RegisterTurbine(placePos, 310.0f);
                    if (id > 0u && _voxelWorld != null)
                    {
                        int bx = (int)MathF.Floor(placePos.X);
                        int by = (int)MathF.Floor(placePos.Y);
                        int bz = (int)MathF.Floor(placePos.Z);
                        _voxelWorld.SetVoxel(bx, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.MetalSteel));
                        RequestRemesh(RemeshWriter.Construction);
                    }
                    break;
                }

                case TurbineCommandKind.Reset:
                    if (req.TurbineId > 0u) engine.ResetOverspeedTrip(req.TurbineId);
                    else
                    {
                        ReadOnlySpan<MagmaVentPressureWheelUnit> units = engine.Units;
                        for (int i = 0; i < units.Length; i++)
                        {
                            if (units[i].OverspeedTripped) engine.ResetOverspeedTrip(units[i].TurbineId);
                        }
                    }
                    break;

                case TurbineCommandKind.SetTargetRpm:
                    engine.SetGovernorTargetRpm(req.FloatValue);
                    break;
            }
        }
    }

    private static void CopyTurbineEngineToFrame(MagmaVentPressureWheelEngine engine, MagmaVentPressureWheelSnapshotFrame frame)
    {
        frame.Summary = engine.LatestSnapshot;
        frame.UnitCount = engine.CopyUnitsTo(frame.Units);
        frame.GovernorTargetRpm = engine.GovernorTargetRpm;
        frame.Initialized = true;
    }

    private void EnsureMagmaVentPressureWheelVisuals()
    {
        if (_magmaVentPressureWheelsRoot != null && IsInstanceValid(_magmaVentPressureWheelsRoot)) return;
        if (!IsInsideTree()) return;

        _magmaVentPressureWheelsRoot = new Node3D { Name = "MagmaVentPressureWheelsRoot", Visible = false };
        AddChild(_magmaVentPressureWheelsRoot);

        _turbineHousingMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildPressureWheelHousingMicroVoxels());
        _turbineRotorMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildPressureWheelRotorMicroVoxels());
        _turbineMatNominal ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, EmissionEnabled = true, Emission = new GColor(0.20f, 0.72f, 0.85f),
            EmissionEnergyMultiplier = 0.25f, Metallic = 0.45f, Roughness = 0.42f, CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _turbineMatTripped ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, EmissionEnabled = true, Emission = new GColor(0.95f, 0.22f, 0.16f),
            EmissionEnergyMultiplier = 0.85f, Metallic = 0.45f, Roughness = 0.42f, CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _turbineRotorMat ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, Metallic = 0.75f, Roughness = 0.28f, CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        for (int i = 0; i < MagmaVentPressureWheelEngine.MaxTurbines; i++)
        {
            var unitRoot = new Node3D { Name = $"MagmaVentPressureWheelUnit_{i}", Visible = false };
            var housing = new MeshInstance3D { Name = $"Housing_{i}", Mesh = _turbineHousingMesh, MaterialOverride = _turbineMatNominal };
            var rotor = new MeshInstance3D { Name = $"Rotor_{i}", Mesh = _turbineRotorMesh, MaterialOverride = _turbineRotorMat, Position = new GVector3(0.0f, 0.92f, 0.0f) };
            var label = new Label3D
            {
                Name = $"Telemetry_{i}", Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new GVector3(0.0f, 2.35f, 0.0f), PixelSize = 0.0085f, FontSize = 24, OutlineSize = 5, NoDepthTest = false
            };

            unitRoot.AddChild(housing);
            unitRoot.AddChild(rotor);
            unitRoot.AddChild(label);
            _magmaVentPressureWheelsRoot.AddChild(unitRoot);

            _turbineUnitNodes[i] = unitRoot;
            _turbineHousingMeshes[i] = housing;
            _turbineRotorNodes[i] = rotor;
            _turbineTelemetryLabels[i] = label;
        }
    }

    private static ToolMicroVoxel[] BuildPressureWheelHousingMicroVoxels() => new[]
    {
        new ToolMicroVoxel(new SVector3(0.0f, 0.14f, 0.0f), new SVector3(1.15f, 0.28f, 1.15f), VoxelToolModelGenerator.SteelShadow, MaterialId.RockObsidian),
        new ToolMicroVoxel(new SVector3(0.0f, 0.36f, 0.0f), new SVector3(0.92f, 0.16f, 0.92f), VoxelToolModelGenerator.SteelBody, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(-0.38f, 0.72f, 0.0f), new SVector3(0.22f, 0.56f, 0.68f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.38f, 0.72f, 0.0f), new SVector3(0.22f, 0.56f, 0.68f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 0.54f, -0.34f), new SVector3(0.54f, 0.24f, 0.22f), VoxelToolModelGenerator.BronzeShadow, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.0f, 1.38f, -0.18f), new SVector3(0.42f, 0.34f, 0.34f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalBronze),
        new ToolMicroVoxel(new SVector3(0.0f, 1.66f, -0.18f), new SVector3(0.26f, 0.24f, 0.26f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalBronze),
        new ToolMicroVoxel(new SVector3(0.0f, 1.24f, 0.32f), new SVector3(0.24f, 0.52f, 0.24f), VoxelToolModelGenerator.SteelHighlight, MaterialId.MetalSteel)
    };

    private static ToolMicroVoxel[] BuildPressureWheelRotorMicroVoxels() => new[]
    {
        new ToolMicroVoxel(new SVector3(0.0f, 0.0f, 0.0f), new SVector3(0.22f, 0.22f, 0.84f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.0f, 0.28f, 0.0f), new SVector3(0.09f, 0.38f, 0.34f), VoxelToolModelGenerator.SteelHighlight, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, -0.28f, 0.0f), new SVector3(0.09f, 0.38f, 0.34f), VoxelToolModelGenerator.SteelHighlight, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.28f, 0.0f, 0.0f), new SVector3(0.38f, 0.09f, 0.34f), VoxelToolModelGenerator.SteelBevel, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(-0.28f, 0.0f, 0.0f), new SVector3(0.38f, 0.09f, 0.34f), VoxelToolModelGenerator.SteelBevel, MaterialId.MetalSteel)
    };
}
