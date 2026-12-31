using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreClockFrame = Chimera.Core.Physics.QuicksilverPendulumClockSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="QuicksilverPendulumClockEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> state, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> carved granite bell towers, articulated quicksilver bob
/// pendulums, anchor-escapement gear wheels, torsion-spring counterweight drums, bronze watch
/// hands, flared tower chime bells, and rune-watch cadence sync arcs using procedural bump-mapped
/// <see cref="ShaderMaterial"/>s (<c>cull_back</c>, <c>depth_draw_opaque</c>,
/// <c>CastShadow = On</c>), injects bell acoustic pressure waves into
/// <see cref="VolumetricAcousticWaveEngine"/> on the main thread, displays per-tower
/// <see cref="Label3D"/> readouts, exposes an F3 debug line, and handles
/// <c>/pendulumclock [status|spawn|wind|chime|adjust|mode|interval|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum QuicksilverClockCommandKind : byte
    {
        Spawn = 0,
        WindSpring = 1,
        StrikeBell = 2,
        AdjustBob = 3,
        SetMode = 4,
        SetInterval = 5,
        Reset = 6
    }

    private readonly record struct QuicksilverClockCommandRequest(
        QuicksilverClockCommandKind Kind,
        uint ClockId,
        SVector3 Position,
        QuicksilverClockCadenceMode CadenceMode,
        uint CountArg,
        float FloatA,
        float FloatB,
        float FloatC);

    private readonly object _quicksilverClockLock = new();
    private QuicksilverPendulumClockEngine? _quicksilverClockEngine;
    private readonly QuicksilverPendulumClockSnapshot _quicksilverClockFallbackSnapshot = new();
    private readonly ConcurrentQueue<QuicksilverClockCommandRequest> _pendingQuicksilverClockRequests = new();
    private bool _quicksilverClockInitialized;
    private uint _inspectedQuicksilverClockId = 1u;

    private Node3D? _quicksilverClockRoot;
    private ArrayMesh? _clockTowerGraniteMesh;
    private ArrayMesh? _clockPendulumRodMesh;
    private ArrayMesh? _clockQuicksilverBobMesh;
    private ArrayMesh? _clockEscapementWheelMesh;
    private ArrayMesh? _clockTorsionDrumMesh;
    private ArrayMesh? _clockCounterweightMesh;
    private ArrayMesh? _clockDialHandMesh;
    private ArrayMesh? _clockBronzeBellMesh;
    private ArrayMesh? _clockSyncArcMesh;

    private readonly ShaderMaterial?[] _clockGraniteMaterials = new ShaderMaterial?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly ShaderMaterial?[] _clockBronzeMaterials = new ShaderMaterial?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly ShaderMaterial?[] _clockQuicksilverMaterials = new ShaderMaterial?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly ShaderMaterial?[] _clockBellMaterials = new ShaderMaterial?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly ShaderMaterial?[] _clockSyncMaterials = new ShaderMaterial?[QuicksilverPendulumClockEngine.MaxSyncLinks];

    private readonly Node3D?[] _clockTowerRoots = new Node3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly Node3D?[] _clockPendulumPivots = new Node3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly MeshInstance3D?[] _clockPendulumRods = new MeshInstance3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly MeshInstance3D?[] _clockQuicksilverBobs = new MeshInstance3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly MeshInstance3D?[] _clockEscapementWheels = new MeshInstance3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly MeshInstance3D?[] _clockTorsionDrums = new MeshInstance3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly MeshInstance3D?[] _clockCounterweights = new MeshInstance3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly MeshInstance3D?[] _clockMinuteHands = new MeshInstance3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly MeshInstance3D?[] _clockHourHands = new MeshInstance3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly MeshInstance3D?[] _clockBronzeBells = new MeshInstance3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly Label3D?[] _clockLabels = new Label3D?[QuicksilverPendulumClockEngine.MaxClocks];
    private readonly MeshInstance3D?[] _clockSyncLinkMeshes = new MeshInstance3D?[QuicksilverPendulumClockEngine.MaxSyncLinks];

    private ulong _lastClockLabelRefreshTick = ulong.MaxValue;
    private ulong _lastClockAcousticInjectTick = ulong.MaxValue;
    private uint _lastClockInspectedRenderId = uint.MaxValue;

    public DoubleBufferedSnapshot<QuicksilverPendulumClockSnapshot>? QuicksilverPendulumClockSnapshotBuffer =>
        _quicksilverClockEngine?.SnapshotBuffer;

    public QuicksilverPendulumClockSnapshot LatestQuicksilverPendulumClockSnapshot =>
        _quicksilverClockEngine?.SnapshotBuffer.Current ?? _quicksilverClockFallbackSnapshot;

    public void InitQuicksilverPendulumClocks()
    {
        SVector3 anchorMasterTower = ResolveProceduralQuicksilverClockAnchor(
            _shelterCenterPos.X + 10.5f,
            _shelterCenterPos.Z + 8.0f);
        SVector3 anchorWatchTower = ResolveProceduralQuicksilverClockAnchor(
            _shelterCenterPos.X - 8.5f,
            _shelterCenterPos.Z + 11.5f);

        lock (_quicksilverClockLock)
        {
            _quicksilverClockEngine ??= new QuicksilverPendulumClockEngine();
            _quicksilverClockEngine.Reset();
            _quicksilverClockEngine.AttachFluxBus(_causalFluxBus);
            _quicksilverClockEngine.AttachUnifiedField(_unifiedPotentialField);
            _quicksilverClockEngine.SetAcousticGridAnchor(new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            uint idMaster = _quicksilverClockEngine.RegisterClock(
                anchorMasterTower,
                facingYawRad: -0.25f,
                nominalLengthM: QuicksilverPendulumClockEngine.DefaultNominalLengthM,
                quicksilverFill01: QuicksilverPendulumClockEngine.OptimalQuicksilverFill01,
                initialWind01: 0.90f,
                bellFundamentalFreqHz: 293.66f,
                cadenceMode: QuicksilverClockCadenceMode.RuneSyncMaster,
                chimeIntervalSec: 18.0f,
                signalRangeMeters: 36.0f);

            _quicksilverClockEngine.RegisterClock(
                anchorWatchTower,
                facingYawRad: 0.30f,
                nominalLengthM: 1.28f,
                quicksilverFill01: 0.78f,
                initialWind01: 0.84f,
                bellFundamentalFreqHz: 220.0f,
                cadenceMode: QuicksilverClockCadenceMode.Watchkeeping,
                chimeIntervalSec: 22.0f,
                signalRangeMeters: 34.0f);

            if (idMaster != 0u) _inspectedQuicksilverClockId = idMaster;

            _quicksilverClockEngine.Step(0UL, _voxelWorld, _unifiedPotentialField, acousticEngine: null, _causalFluxBus);
            _quicksilverClockInitialized = true;
        }
    }

    public void StepQuicksilverPendulumClocksInWorker(ulong microTick)
    {
        if (!_quicksilverClockInitialized)
        {
            InitQuicksilverPendulumClocks();
        }

        lock (_quicksilverClockLock)
        {
            if (_quicksilverClockEngine == null) return;

            while (_pendingQuicksilverClockRequests.TryDequeue(out QuicksilverClockCommandRequest req))
            {
                ApplyQuicksilverClockCommandLocked(req);
            }

            _quicksilverClockEngine.UpdateSimulation(
                microTick,
                QuicksilverPendulumClockEngine.FixedDeltaTime,
                _voxelWorld,
                _unifiedPotentialField,
                acousticEngine: null,
                _causalFluxBus);
        }
    }

    public void RenderQuicksilverPendulumClocks()
    {
        QuicksilverPendulumClockSnapshot snap = LatestQuicksilverPendulumClockSnapshot;
        if (!snap.Initialized) return;

        EnsureQuicksilverClockVisualRoot();
        if (_quicksilverClockRoot == null ||
            _clockTowerGraniteMesh == null ||
            _clockPendulumRodMesh == null ||
            _clockQuicksilverBobMesh == null ||
            _clockEscapementWheelMesh == null ||
            _clockTorsionDrumMesh == null ||
            _clockCounterweightMesh == null ||
            _clockDialHandMesh == null ||
            _clockBronzeBellMesh == null ||
            _clockSyncArcMesh == null)
        {
            return;
        }

        _quicksilverClockRoot.Visible = !_isPaused && snap.ClockCount > 0;
        if (!_quicksilverClockRoot.Visible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * QuicksilverPendulumClockEngine.FixedDeltaTime;
        bool refreshLabels = _lastClockLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastClockLabelRefreshTick >= 15UL ||
                             _lastClockInspectedRenderId != _inspectedQuicksilverClockId;
        if (refreshLabels)
        {
            _lastClockLabelRefreshTick = tick;
            _lastClockInspectedRenderId = _inspectedQuicksilverClockId;
        }

        bool injectAcousticsThisFrame = _volumetricAcoustics != null &&
                                        (_lastClockAcousticInjectTick == ulong.MaxValue ||
                                         tick - _lastClockAcousticInjectTick >= 5UL);
        if (injectAcousticsThisFrame)
        {
            _lastClockAcousticInjectTick = tick;
        }

        for (int i = 0; i < QuicksilverPendulumClockEngine.MaxClocks; i++)
        {
            bool active = i < snap.ClockCount && snap.Clocks[i].IsActive != 0;
            if (!active)
            {
                if (_clockTowerRoots[i] != null) _clockTowerRoots[i]!.Visible = false;
                continue;
            }

            ref readonly QuicksilverPendulumClockNode clock = ref snap.Clocks[i];
            EnsureQuicksilverClockVisual(i);

            Node3D towerRoot = _clockTowerRoots[i]!;
            Node3D pendulumPivot = _clockPendulumPivots[i]!;
            MeshInstance3D pendulumRod = _clockPendulumRods[i]!;
            MeshInstance3D quicksilverBob = _clockQuicksilverBobs[i]!;
            MeshInstance3D escapementWheel = _clockEscapementWheels[i]!;
            MeshInstance3D torsionDrum = _clockTorsionDrums[i]!;
            MeshInstance3D counterweight = _clockCounterweights[i]!;
            MeshInstance3D minuteHand = _clockMinuteHands[i]!;
            MeshInstance3D hourHand = _clockHourHands[i]!;
            MeshInstance3D bronzeBell = _clockBronzeBells[i]!;

            ShaderMaterial graniteMat = _clockGraniteMaterials[i]!;
            ShaderMaterial bronzeMat = _clockBronzeMaterials[i]!;
            ShaderMaterial hgMat = _clockQuicksilverMaterials[i]!;
            ShaderMaterial bellMat = _clockBellMaterials[i]!;
            Label3D label = _clockLabels[i]!;

            towerRoot.Visible = true;
            towerRoot.GlobalPosition = new GVector3(clock.Position.X, clock.Position.Y, clock.Position.Z);
            towerRoot.Rotation = new GVector3(0.0f, clock.FacingYawRad, 0.0f);

            float hgTemp01 = Math.Clamp((clock.QuicksilverTempK - 250.0f) / 140.0f, 0.0f, 1.0f);
            float bellRing01 = Math.Clamp(clock.BellVibrationAmplitude01, 0.0f, 1.0f);
            float syncGlow01 = Math.Clamp(clock.RuneSyncClarity01, 0.0f, 1.0f);
            GColor cadenceTint = SelectClockCadenceTint(clock.OperationalState, clock.CadenceMode);

            graniteMat.SetShaderParameter(ApparatusUniforms.Get("u_tremor01"), clock.SeismicTremorIntensity01);
            graniteMat.SetShaderParameter(ApparatusUniforms.Get("u_sync_glow01"), syncGlow01);
            graniteMat.SetShaderParameter(ApparatusUniforms.Get("u_rune_tint"), cadenceTint);
            graniteMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_wind01"), clock.TorsionWind01);
            bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_bell_ring01"), bellRing01);

            hgMat.SetShaderParameter(ApparatusUniforms.Get("u_hg_fill01"), clock.QuicksilverFill01);
            hgMat.SetShaderParameter(ApparatusUniforms.Get("u_hg_temp01"), hgTemp01);
            hgMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (clock.ClockId * 0.4f));

            bellMat.SetShaderParameter(ApparatusUniforms.Get("u_bell_ring01"), bellRing01);
            bellMat.SetShaderParameter(ApparatusUniforms.Get("u_rune_tint"), cadenceTint);
            bellMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (clock.ClockId * 0.7f));

            // Articulated pendulum rod & liquid quicksilver bob
            float lengthScale = Math.Clamp(clock.EffectiveLengthM / QuicksilverPendulumClockEngine.DefaultNominalLengthM, 0.55f, 1.85f);
            pendulumPivot.Rotation = new GVector3(0.0f, 0.0f, clock.PendulumAngleRad);
            pendulumRod.Scale = new GVector3(1.0f, lengthScale, 1.0f);

            float bobCenterY = -1.62f * lengthScale;
            float hgColumnScale = 0.55f + (0.65f * clock.QuicksilverFill01);
            quicksilverBob.Position = new GVector3(0.0f, bobCenterY, 0.0f);
            quicksilverBob.Scale = new GVector3(1.0f, hgColumnScale, 1.0f);

            // Escapement wheel, torsion drum, counterweight & watch dial hands
            escapementWheel.Rotation = new GVector3(0.0f, 0.0f, -clock.EscapementWheelAngleRad);
            torsionDrum.Rotation = new GVector3(0.0f, 0.0f, clock.TorsionWind01 * MathF.Tau * 2.0f);

            float cwY = 0.72f + (1.25f * clock.CounterweightHeight01);
            counterweight.Position = new GVector3(0.46f, cwY, 0.0f);

            minuteHand.Rotation = new GVector3(0.0f, 0.0f, -clock.MinuteHandAngleRad);
            hourHand.Rotation = new GVector3(0.0f, 0.0f, -clock.HourHandAngleRad);

            // Cast bronze tower bell swing & shimmer during hammer chimes
            float bellSwing = bellRing01 > 0.005f
                ? bellRing01 * 0.19f * MathF.Sin((simTimeSec * 14.0f) + clock.ClockId)
                : 0.0f;
            bronzeBell.Rotation = new GVector3(bellSwing, 0.0f, bellSwing * 0.45f);

            // Main-thread thread-safe acoustic impulse injection into VolumetricAcousticWaveEngine
            if (injectAcousticsThisFrame && clock.BellAcousticPowerWatts > 0.015f && _volumetricAcoustics != null)
            {
                int gx = (int)MathF.Floor(clock.Position.X) - (int)_shelterCenterPos.X + (_volumetricAcoustics.DimX / 2);
                int gy = (int)MathF.Floor(clock.Position.Y + 3.2f) - (int)_shelterCenterPos.Y + (_volumetricAcoustics.DimY / 2);
                int gz = (int)MathF.Floor(clock.Position.Z) - (int)_shelterCenterPos.Z + (_volumetricAcoustics.DimZ / 2);
                if (gx >= 0 && gx < _volumetricAcoustics.DimX &&
                    gy >= 0 && gy < _volumetricAcoustics.DimY &&
                    gz >= 0 && gz < _volumetricAcoustics.DimZ)
                {
                    float impulsePa = Math.Clamp(MathF.Sqrt(clock.BellAcousticPowerWatts) * 1.55f, 0.05f, 40.0f);
                    _volumetricAcoustics.InjectImpulse(gx, gy, gz, impulsePa);
                }
            }

            if (refreshLabels)
            {
                string watchMark = clock.ClockId == _inspectedQuicksilverClockId ? " [WATCHED]" : string.Empty;
                string anchorTag = clock.IsAnchoredInStone != 0 ? "STONE-ANCHORED" : "UNANCHORED";
                label.Position = new GVector3(0.0f, 5.15f, 0.0f);
                label.Text =
                    $"QUICKSILVER CLOCK TOWER #{clock.ClockId} [{clock.OperationalState} | {clock.CadenceMode}]{watchMark}\n" +
                    $"Spring={clock.TorsionWind01:P0} ({clock.TorsionTorqueNm:F1}Nm) | Beats={clock.EscapementBeatCount} | {anchorTag}\n" +
                    $"Quicksilver={clock.QuicksilverTempK:F0}K ({clock.QuicksilverTempC:F0}C) Fill={clock.QuicksilverFill01:P0} | Drift={clock.TimingDriftSecPerDay:+0.0;-0.0;0.0}s/day | Tremor={clock.SeismicTremorIntensity01:P0}\n" +
                    $"Bell={clock.BellFundamentalFreqHz:F1}Hz SPL={clock.BellSoundPressureLevelDb:F1}dB (Chimes:{clock.TotalChimeCount}) | Next={clock.ChimeCountdownSec:F1}s | Sync={clock.RuneSyncClarity01:P0}";
            }
        }

        for (int s = 0; s < QuicksilverPendulumClockEngine.MaxSyncLinks; s++)
        {
            bool activeLink = s < snap.SyncLinkCount && snap.SyncLinks[s].IsActive != 0;
            if (!activeLink)
            {
                if (_clockSyncLinkMeshes[s] != null) _clockSyncLinkMeshes[s]!.Visible = false;
                continue;
            }

            ref readonly RuneWatchSyncLink link = ref snap.SyncLinks[s];
            EnsureQuicksilverSyncLinkVisual(s);

            MeshInstance3D arcMesh = _clockSyncLinkMeshes[s]!;
            ShaderMaterial arcMat = _clockSyncMaterials[s]!;
            arcMesh.Visible = true;

            GVector3 origin = new GVector3(link.Origin.X, link.Origin.Y, link.Origin.Z);
            GVector3 target = new GVector3(link.TerminalPoint.X, link.TerminalPoint.Y, link.TerminalPoint.Z);
            GVector3 span = target - origin;
            float dist = span.Length();
            if (dist < 0.05f)
            {
                arcMesh.Visible = false;
                continue;
            }

            GVector3 dir = span / dist;
            GVector3 refUp = MathF.Abs(dir.Y) < 0.92f ? GVector3.Up : GVector3.Forward;
            GVector3 right = refUp.Cross(dir).Normalized();
            GVector3 up = dir.Cross(right).Normalized();

            float thickness = 0.045f + (0.065f * link.SyncClarity01);
            var basis = new Basis(right * thickness, up * thickness, dir * dist);
            arcMesh.Transform = new Transform3D(basis, origin);

            GColor linkTint = link.HasRockOcclusion
                ? new GColor(0.92f, 0.56f, 0.28f)
                : new GColor(0.76f, 0.90f, 1.00f);
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_sync_tint"), linkTint);
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_clarity"), 0.35f + (1.20f * link.SyncClarity01));
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + link.PhaseErrorRad);
        }
    }

    public string BuildQuicksilverPendulumClocksDebugLine()
    {
        QuicksilverPendulumClockSnapshot snap = LatestQuicksilverPendulumClockSnapshot;
        if (!snap.Initialized) return "Quicksilver Pendulum Clocks: Offline";
        CoreClockFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Quicksilver Clocks: {f.ActiveClockCount} (Ticking:{f.TickingClockCount} Chiming:{f.ChimingClockCount} Detuned:{f.SeismicDetunedCount} RuneSync:{f.ActiveSyncLinkCount}) | " +
            $"Spring={f.MeanTorsionWind01:P0} | HgTemp={f.MeanQuicksilverTempK:F0}K | Drift={f.MeanAbsoluteDriftSecPerDay:F1}s/day | " +
            $"BellPeak={f.PeakBellLevelDb:F1}dB ({f.TotalBellAcousticPowerWatts:F2}W) [/pendulumclock]");
    }

    public bool TryHandleQuicksilverPendulumClockCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#b8e4ff]{BuildQuicksilverPendulumClocksDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralQuicksilverClockAnchor(_cameraController.HeroPosition.X + 4.0f, _cameraController.HeroPosition.Z + 4.0f)
                    : ResolveProceduralQuicksilverClockAnchor(_shelterCenterPos.X + 10.0f, _shelterCenterPos.Z + 9.0f);
                float lengthM = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedLen)
                    ? parsedLen
                    : QuicksilverPendulumClockEngine.DefaultNominalLengthM;
                float hgFill = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFill)
                    ? parsedFill
                    : QuicksilverPendulumClockEngine.OptimalQuicksilverFill01;
                float bellHz = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedBell)
                    ? parsedBell
                    : QuicksilverPendulumClockEngine.DefaultBellFreqHz;
                _pendingQuicksilverClockRequests.Enqueue(new QuicksilverClockCommandRequest(
                    QuicksilverClockCommandKind.Spawn, 0u, p, QuicksilverClockCadenceMode.Watchkeeping, 0u, lengthM, hgFill, bellHz));
                _commandChat?.AddLogMessage($"[color=#b8e4ff]Queued quicksilver pendulum clock tower (L={lengthM:F2}m, Hg={hgFill:P0}, Bell={bellHz:F1}Hz).[/color]");
                return true;
            }

            case "wind":
            {
                uint cid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedQuicksilverClockId;
                float delta = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedDelta)
                    ? parsedDelta
                    : 0.50f;
                _pendingQuicksilverClockRequests.Enqueue(new QuicksilverClockCommandRequest(
                    QuicksilverClockCommandKind.WindSpring, cid, SVector3.Zero, QuicksilverClockCadenceMode.Watchkeeping, 0u, delta, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#b8e4ff]Queued torsion-spring winding (+{delta:P0}) on clock tower #{cid}.[/color]");
                return true;
            }

            case "chime":
            {
                uint cid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedQuicksilverClockId;
                uint strikes = parts.Length >= 4 && uint.TryParse(parts[3], out uint parsedStrikes) ? parsedStrikes : 3u;
                float intensity = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedInt)
                    ? parsedInt
                    : 1.0f;
                _pendingQuicksilverClockRequests.Enqueue(new QuicksilverClockCommandRequest(
                    QuicksilverClockCommandKind.StrikeBell, cid, SVector3.Zero, QuicksilverClockCadenceMode.Watchkeeping, strikes, intensity, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#b8e4ff]Queued {strikes} bronze-bell chime strike(s) on clock tower #{cid}.[/color]");
                return true;
            }

            case "adjust":
            {
                uint cid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedQuicksilverClockId;
                float trimM = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedTrim)
                    ? parsedTrim
                    : 0.0f;
                float hgFill = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFill)
                    ? parsedFill
                    : -1.0f;
                _pendingQuicksilverClockRequests.Enqueue(new QuicksilverClockCommandRequest(
                    QuicksilverClockCommandKind.AdjustBob, cid, SVector3.Zero, QuicksilverClockCadenceMode.Watchkeeping, 0u, trimM, hgFill, 0.0f));
                _commandChat?.AddLogMessage($"[color=#b8e4ff]Queued pendulum bob trim ({trimM:+0.000;-0.000;0.000}m) on clock tower #{cid}.[/color]");
                return true;
            }

            case "mode":
            {
                uint cid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedQuicksilverClockId;
                string modeArg = parts.Length >= 4 ? parts[3].ToLowerInvariant() : "watch";
                QuicksilverClockCadenceMode mode = ParseClockCadenceMode(modeArg);
                _pendingQuicksilverClockRequests.Enqueue(new QuicksilverClockCommandRequest(
                    QuicksilverClockCommandKind.SetMode, cid, SVector3.Zero, mode, 0u, 0.0f, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#b8e4ff]Queued cadence mode [{mode}] on clock tower #{cid}.[/color]");
                return true;
            }

            case "interval":
            {
                uint cid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedQuicksilverClockId;
                float sec = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedSec)
                    ? parsedSec
                    : QuicksilverPendulumClockEngine.DefaultChimeIntervalSec;
                _pendingQuicksilverClockRequests.Enqueue(new QuicksilverClockCommandRequest(
                    QuicksilverClockCommandKind.SetInterval, cid, SVector3.Zero, QuicksilverClockCadenceMode.Watchkeeping, 0u, sec, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#b8e4ff]Queued chime cadence interval ({sec:F1}s) on clock tower #{cid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedQuicksilverClockId;
                _inspectedQuicksilverClockId = targetId;
                QuicksilverPendulumClockSnapshot snap = LatestQuicksilverPendulumClockSnapshot;
                if (TryFindQuicksilverClockInSnapshot(snap, targetId, out QuicksilverPendulumClockNode clock))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#b8e4ff]Clock Tower #{clock.ClockId} [{clock.OperationalState} | {clock.CadenceMode}] " +
                        $"Len={clock.EffectiveLengthM:F4}m (Nom={clock.NominalLengthM:F2}m, Trim={clock.BobTrimMeters:+0.000;-0.000;0.000}m) | " +
                        $"Hg={clock.QuicksilverFill01:P0} @ {clock.QuicksilverTempK:F1}K | Spring={clock.TorsionWind01:P0} ({clock.TorsionTorqueNm:F1}Nm) | " +
                        $"Tremor={clock.SeismicTremorIntensity01:P0} | Drift={clock.TimingDriftSecPerDay:+0.0;-0.0;0.0}s/day | " +
                        $"Bell={clock.BellFundamentalFreqHz:F1}Hz SPL={clock.BellSoundPressureLevelDb:F1}dB ({clock.TotalChimeCount} chimes) | Sync={clock.RuneSyncClarity01:P0}[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Quicksilver clock tower #{targetId} not found in active watch.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingQuicksilverClockRequests.Enqueue(new QuicksilverClockCommandRequest(
                    QuicksilverClockCommandKind.Reset, 0u, SVector3.Zero, QuicksilverClockCadenceMode.Watchkeeping, 0u, 0.0f, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued quicksilver pendulum clocks reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /pendulumclock [status|spawn [len_m] [hg01] [bell_hz]|wind [id] [delta01]|chime [id] [strikes] [int]|adjust [id] [trim_m] [hg01]|mode [id] [watch|master|forge|seismic|dormant]|interval [id] [sec]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindQuicksilverClockInSnapshot(
        QuicksilverPendulumClockSnapshot snap,
        uint clockId,
        out QuicksilverPendulumClockNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.ClockCount, snap.Clocks.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Clocks[i].IsActive != 0 && snap.Clocks[i].ClockId == clockId)
                {
                    found = snap.Clocks[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyQuicksilverClockCommandLocked(QuicksilverClockCommandRequest req)
    {
        if (_quicksilverClockEngine == null) return;
        switch (req.Kind)
        {
            case QuicksilverClockCommandKind.Spawn:
            {
                uint id = _quicksilverClockEngine.RegisterClock(
                    req.Position,
                    facingYawRad: 0.0f,
                    nominalLengthM: req.FloatA,
                    quicksilverFill01: req.FloatB,
                    initialWind01: 0.88f,
                    bellFundamentalFreqHz: req.FloatC,
                    cadenceMode: req.CadenceMode,
                    chimeIntervalSec: QuicksilverPendulumClockEngine.DefaultChimeIntervalSec,
                    signalRangeMeters: QuicksilverPendulumClockEngine.DefaultSignalRangeMeters);
                if (id != 0u) _inspectedQuicksilverClockId = id;
                break;
            }
            case QuicksilverClockCommandKind.WindSpring:
                _quicksilverClockEngine.WindTorsionSpring(req.ClockId, req.FloatA);
                break;
            case QuicksilverClockCommandKind.StrikeBell:
                _quicksilverClockEngine.StrikeChimeBell(req.ClockId, req.FloatA, req.CountArg);
                break;
            case QuicksilverClockCommandKind.AdjustBob:
                _quicksilverClockEngine.AdjustPendulumBob(req.ClockId, req.FloatA, req.FloatB);
                break;
            case QuicksilverClockCommandKind.SetMode:
                _quicksilverClockEngine.SetWatchCadenceMode(req.ClockId, req.CadenceMode);
                break;
            case QuicksilverClockCommandKind.SetInterval:
                _quicksilverClockEngine.SetChimeIntervalSeconds(req.ClockId, req.FloatA);
                break;
            case QuicksilverClockCommandKind.Reset:
                _quicksilverClockEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralQuicksilverClockAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private static QuicksilverClockCadenceMode ParseClockCadenceMode(string token) => token switch
    {
        "master" or "sync" or "runesync" => QuicksilverClockCadenceMode.RuneSyncMaster,
        "forge" or "chime" => QuicksilverClockCadenceMode.ForgeChimeCadence,
        "seismic" or "tremor" or "sentinel" => QuicksilverClockCadenceMode.SeismicSentinel,
        "dormant" or "stop" or "off" => QuicksilverClockCadenceMode.Dormant,
        _ => QuicksilverClockCadenceMode.Watchkeeping
    };

    private static GColor SelectClockCadenceTint(
        QuicksilverClockOperationalState state,
        QuicksilverClockCadenceMode mode)
    {
        if (state == QuicksilverClockOperationalState.FloodedOrJammed) return new GColor(0.30f, 0.45f, 0.68f);
        if (state == QuicksilverClockOperationalState.SpringExhausted || state == QuicksilverClockOperationalState.Stopped)
        {
            return new GColor(0.34f, 0.30f, 0.28f);
        }
        if (state == QuicksilverClockOperationalState.SeismicDetuned) return new GColor(0.98f, 0.38f, 0.20f);
        if (state == QuicksilverClockOperationalState.ChimingBell) return new GColor(1.00f, 0.82f, 0.34f);

        return mode switch
        {
            QuicksilverClockCadenceMode.RuneSyncMaster => new GColor(0.70f, 0.92f, 1.00f),
            QuicksilverClockCadenceMode.ForgeChimeCadence => new GColor(1.00f, 0.62f, 0.24f),
            QuicksilverClockCadenceMode.SeismicSentinel => new GColor(0.98f, 0.52f, 0.28f),
            _ => new GColor(0.78f, 0.84f, 0.94f)
        };
    }
}
