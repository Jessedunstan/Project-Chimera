using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreMonolithFrame = Chimera.Core.Physics.ObsidianTuningMonolithSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="ObsidianTuningMonolithEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> state, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> fluted volcanic-glass tuning monoliths, articulated
/// bronze striker mallets, standing cavern-wave halo rings, acoustic ore-vein shimmer beacons,
/// and sympathetic rune-spire chorus arcs using procedural bump-mapped <see cref="ShaderMaterial"/>s
/// (<c>cull_back</c>, <c>depth_draw_opaque</c>, <c>CastShadow = On</c>), injects standing-wave
/// acoustic pressure into <see cref="VolumetricAcousticWaveEngine"/> on the main thread, displays
/// per-monolith <see cref="Label3D"/> readouts, exposes an F3 debug line, and handles
/// <c>/tuningmonolith [status|spawn|strike|mode|tune|mute|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum ObsidianMonolithCommandKind : byte
    {
        Spawn = 0,
        Strike = 1,
        SetMode = 2,
        Tune = 3,
        Mute = 4,
        Reset = 5
    }

    private readonly record struct ObsidianMonolithCommandRequest(
        ObsidianMonolithCommandKind Kind,
        uint MonolithId,
        SVector3 Position,
        ObsidianMalletStrikeMode StrikeMode,
        bool BoolArg,
        float FloatA,
        float FloatB,
        float FloatC);

    private readonly object _obsidianMonolithLock = new();
    private ObsidianTuningMonolithEngine? _obsidianMonolithEngine;
    private readonly ObsidianTuningMonolithSnapshot _obsidianMonolithFallbackSnapshot = new();
    private readonly ConcurrentQueue<ObsidianMonolithCommandRequest> _pendingObsidianMonolithRequests = new();
    private bool _obsidianMonolithInitialized;
    private uint _inspectedObsidianMonolithId = 1u;

    private Node3D? _obsidianMonolithRoot;
    private ArrayMesh? _monolithBasePlinthMesh;
    private ArrayMesh? _monolithFlutedTineMesh;
    private ArrayMesh? _monolithBronzeMalletMesh;
    private ArrayMesh? _monolithWaveHaloMesh;
    private ArrayMesh? _monolithOreVeinBeaconMesh;
    private ArrayMesh? _monolithChorusArcMesh;

    private readonly ShaderMaterial?[] _monolithObsidianMaterials = new ShaderMaterial?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly ShaderMaterial?[] _monolithBronzeMaterials = new ShaderMaterial?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly ShaderMaterial?[] _monolithWaveHaloMaterials = new ShaderMaterial?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly ShaderMaterial?[] _monolithOreMaterials = new ShaderMaterial?[ObsidianTuningMonolithEngine.MaxOreVeinNodes];
    private readonly ShaderMaterial?[] _monolithChorusMaterials = new ShaderMaterial?[ObsidianTuningMonolithEngine.MaxChorusLinks];

    private readonly Node3D?[] _monolithRoots = new Node3D?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly MeshInstance3D?[] _monolithPlinths = new MeshInstance3D?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly MeshInstance3D?[] _monolithLeftTines = new MeshInstance3D?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly MeshInstance3D?[] _monolithRightTines = new MeshInstance3D?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly Node3D?[] _monolithMalletPivots = new Node3D?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly MeshInstance3D?[] _monolithMalletArms = new MeshInstance3D?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly MeshInstance3D?[] _monolithWaveHalos = new MeshInstance3D?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly Label3D?[] _monolithLabels = new Label3D?[ObsidianTuningMonolithEngine.MaxMonoliths];
    private readonly MeshInstance3D?[] _monolithOreBeacons = new MeshInstance3D?[ObsidianTuningMonolithEngine.MaxOreVeinNodes];
    private readonly MeshInstance3D?[] _monolithChorusArcs = new MeshInstance3D?[ObsidianTuningMonolithEngine.MaxChorusLinks];

    private ulong _lastMonolithLabelRefreshTick = ulong.MaxValue;
    private ulong _lastMonolithAcousticInjectTick = ulong.MaxValue;
    private uint _lastMonolithInspectedRenderId = uint.MaxValue;

    public DoubleBufferedSnapshot<ObsidianTuningMonolithSnapshot>? ObsidianTuningMonolithSnapshotBuffer =>
        _obsidianMonolithEngine?.SnapshotBuffer;

    public ObsidianTuningMonolithSnapshot LatestObsidianTuningMonolithSnapshot =>
        _obsidianMonolithEngine?.SnapshotBuffer.Current ?? _obsidianMonolithFallbackSnapshot;

    public void InitObsidianTuningMonoliths()
    {
        SVector3 anchorPrime = ResolveProceduralObsidianMonolithAnchor(
            _shelterCenterPos.X + 12.5f,
            _shelterCenterPos.Z - 7.5f);
        SVector3 anchorFifth = ResolveProceduralObsidianMonolithAnchor(
            _shelterCenterPos.X + 18.0f,
            _shelterCenterPos.Z - 3.0f);

        lock (_obsidianMonolithLock)
        {
            _obsidianMonolithEngine ??= new ObsidianTuningMonolithEngine();
            _obsidianMonolithEngine.Reset();
            _obsidianMonolithEngine.AttachFluxBus(_causalFluxBus);
            _obsidianMonolithEngine.AttachUnifiedField(_unifiedPotentialField);
            _obsidianMonolithEngine.SetAcousticGridAnchor(new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            uint idPrime = _obsidianMonolithEngine.RegisterMonolith(
                anchorPrime,
                facingYawRad: -0.35f,
                heightMeters: ObsidianTuningMonolithEngine.DefaultHeightMeters,
                tineWidthMeters: ObsidianTuningMonolithEngine.DefaultTineWidthMeters,
                tineGapMeters: ObsidianTuningMonolithEngine.DefaultTineGapMeters,
                fluteCount: 6,
                temperingTrimHz: 0.0f,
                strikeMode: ObsidianMalletStrikeMode.ChorusSustain,
                signalRangeMeters: ObsidianTuningMonolithEngine.DefaultSignalRangeMeters);

            // Second spire tuned to a sympathetic fifth (3:2) so rune-spire chorus engages cleanly
            _obsidianMonolithEngine.RegisterMonolith(
                anchorFifth,
                facingYawRad: 0.40f,
                heightMeters: 2.78f,
                tineWidthMeters: 0.24f,
                tineGapMeters: 0.40f,
                fluteCount: 6,
                temperingTrimHz: 0.0f,
                strikeMode: ObsidianMalletStrikeMode.FundamentalStrike,
                signalRangeMeters: ObsidianTuningMonolithEngine.DefaultSignalRangeMeters);

            if (idPrime != 0u)
            {
                _inspectedObsidianMonolithId = idPrime;
                _obsidianMonolithEngine.StrikeMonolith(idPrime, 0.85f, ObsidianMalletStrikeMode.ChorusSustain);
            }

            _obsidianMonolithEngine.Step(0UL, _voxelWorld, _unifiedPotentialField, acousticEngine: null, _causalFluxBus);
            _obsidianMonolithInitialized = true;
        }
    }

    public void StepObsidianTuningMonoliths(ulong microTickIndex)
    {
        if (!_obsidianMonolithInitialized)
        {
            InitObsidianTuningMonoliths();
        }

        lock (_obsidianMonolithLock)
        {
            if (_obsidianMonolithEngine == null) return;

            while (_pendingObsidianMonolithRequests.TryDequeue(out ObsidianMonolithCommandRequest req))
            {
                ApplyObsidianMonolithCommandLocked(req);
            }

            _obsidianMonolithEngine.Step(
                microTickIndex,
                _voxelWorld,
                _unifiedPotentialField,
                acousticEngine: null,
                _causalFluxBus);
        }
    }

    public void UpdateObsidianTuningMonolithsVisuals()
    {
        ObsidianTuningMonolithSnapshot snap = LatestObsidianTuningMonolithSnapshot;
        if (!snap.Initialized) return;

        EnsureObsidianMonolithVisualRoot();
        if (_obsidianMonolithRoot == null ||
            _monolithBasePlinthMesh == null ||
            _monolithFlutedTineMesh == null ||
            _monolithBronzeMalletMesh == null ||
            _monolithWaveHaloMesh == null ||
            _monolithOreVeinBeaconMesh == null ||
            _monolithChorusArcMesh == null)
        {
            return;
        }

        _obsidianMonolithRoot.Visible = !_isPaused && snap.MonolithCount > 0;
        if (!_obsidianMonolithRoot.Visible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * ObsidianTuningMonolithEngine.FixedDeltaTime;
        bool refreshLabels = _lastMonolithLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastMonolithLabelRefreshTick >= 15UL ||
                             _lastMonolithInspectedRenderId != _inspectedObsidianMonolithId;
        if (refreshLabels)
        {
            _lastMonolithLabelRefreshTick = tick;
            _lastMonolithInspectedRenderId = _inspectedObsidianMonolithId;
        }

        bool injectAcousticsThisFrame = _volumetricAcoustics != null &&
                                        (_lastMonolithAcousticInjectTick == ulong.MaxValue ||
                                         tick - _lastMonolithAcousticInjectTick >= 5UL);
        if (injectAcousticsThisFrame)
        {
            _lastMonolithAcousticInjectTick = tick;
        }

        for (int i = 0; i < ObsidianTuningMonolithEngine.MaxMonoliths; i++)
        {
            bool active = i < snap.MonolithCount && snap.Monoliths[i].IsActive != 0;
            if (!active)
            {
                if (_monolithRoots[i] != null) _monolithRoots[i]!.Visible = false;
                continue;
            }

            ref readonly ObsidianMonolithNode monolith = ref snap.Monoliths[i];
            EnsureObsidianMonolithVisual(i);

            Node3D root = _monolithRoots[i]!;
            MeshInstance3D leftTine = _monolithLeftTines[i]!;
            MeshInstance3D rightTine = _monolithRightTines[i]!;
            Node3D malletPivot = _monolithMalletPivots[i]!;
            MeshInstance3D waveHalo = _monolithWaveHalos[i]!;
            ShaderMaterial obsidianMat = _monolithObsidianMaterials[i]!;
            ShaderMaterial bronzeMat = _monolithBronzeMaterials[i]!;
            ShaderMaterial haloMat = _monolithWaveHaloMaterials[i]!;
            Label3D label = _monolithLabels[i]!;

            root.Visible = true;
            root.GlobalPosition = new GVector3(monolith.Position.X, monolith.Position.Y, monolith.Position.Z);
            root.Rotation = new GVector3(0.0f, monolith.FacingYawRad, 0.0f);

            float heightScale = Math.Clamp(monolith.HeightMeters / ObsidianTuningMonolithEngine.DefaultHeightMeters, 0.50f, 1.95f);
            float widthScale = Math.Clamp(monolith.TineWidthMeters / ObsidianTuningMonolithEngine.DefaultTineWidthMeters, 0.55f, 1.90f);
            float halfGap = Math.Clamp(monolith.TineGapMeters * 0.5f, 0.14f, 0.65f);
            float amp01 = Math.Clamp(monolith.StandingWaveAmplitude01, 0.0f, 1.0f);
            float vibOffset = monolith.StandingWaveDisplacement01 * 0.028f;

            leftTine.Position = new GVector3(-halfGap - vibOffset, 0.52f, 0.0f);
            leftTine.Scale = new GVector3(widthScale, heightScale, widthScale);
            leftTine.Rotation = new GVector3(0.0f, 0.0f, vibOffset * 0.35f);

            rightTine.Position = new GVector3(halfGap + vibOffset, 0.52f, 0.0f);
            rightTine.Scale = new GVector3(widthScale, heightScale, widthScale);
            rightTine.Rotation = new GVector3(0.0f, 0.0f, -vibOffset * 0.35f);

            malletPivot.Position = new GVector3(halfGap + 0.32f, 0.95f * heightScale, 0.28f);
            malletPivot.Rotation = new GVector3(0.0f, 0.0f, monolith.MalletSwingAngleRad);

            GColor stateTint = SelectMonolithStateTint(monolith.OperationalState, monolith.StrikeMode);
            obsidianMat.SetShaderParameter(ApparatusUniforms.Get("u_wave_amp01"), amp01);
            obsidianMat.SetShaderParameter(ApparatusUniforms.Get("u_overtone_ratio"), monolith.OvertoneRatio);
            obsidianMat.SetShaderParameter(ApparatusUniforms.Get("u_q_factor01"), Math.Clamp(monolith.QualityFactorQ / 90.0f, 0.0f, 1.0f));
            obsidianMat.SetShaderParameter(ApparatusUniforms.Get("u_rune_tint"), stateTint);
            obsidianMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (monolith.MonolithId * 0.45f));

            float strikeGlow = Math.Clamp(monolith.MalletStrikeTimerSec / 0.42f, 0.0f, 1.0f);
            bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_strike_glow01"), strikeGlow);
            bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_wave_amp01"), amp01);
            bronzeMat.SetShaderParameter(ApparatusUniforms.Get("u_rune_tint"), stateTint);

            waveHalo.Visible = amp01 > 0.02f;
            if (waveHalo.Visible)
            {
                float haloY = (0.55f + (0.48f * heightScale)) + (0.14f * MathF.Sin(monolith.StandingWavePhaseRad));
                float haloScale = 1.0f + (0.42f * amp01);
                waveHalo.Position = new GVector3(0.0f, haloY, 0.0f);
                waveHalo.Scale = new GVector3(haloScale, 1.0f + (0.25f * amp01), haloScale);
                waveHalo.Rotation = new GVector3(0.0f, simTimeSec * (0.85f * monolith.OvertoneRatio), 0.0f);

                haloMat.SetShaderParameter(ApparatusUniforms.Get("u_wave_amp01"), amp01);
                haloMat.SetShaderParameter(ApparatusUniforms.Get("u_clarity"), 0.35f + (0.95f * MathF.Max(amp01, monolith.ChorusClarity01)));
                haloMat.SetShaderParameter(ApparatusUniforms.Get("u_halo_tint"), stateTint);
                haloMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + monolith.StandingWavePhaseRad);
            }

            if (injectAcousticsThisFrame && monolith.AcousticPowerWatts > 0.03f && _volumetricAcoustics != null)
            {
                int gx = (int)MathF.Floor(monolith.Position.X) - (int)_shelterCenterPos.X + (_volumetricAcoustics.DimX / 2);
                int gy = (int)MathF.Floor(monolith.Position.Y + (monolith.HeightMeters * 0.65f)) - (int)_shelterCenterPos.Y + (_volumetricAcoustics.DimY / 2);
                int gz = (int)MathF.Floor(monolith.Position.Z) - (int)_shelterCenterPos.Z + (_volumetricAcoustics.DimZ / 2);
                if (gx >= 0 && gx < _volumetricAcoustics.DimX &&
                    gy >= 0 && gy < _volumetricAcoustics.DimY &&
                    gz >= 0 && gz < _volumetricAcoustics.DimZ)
                {
                    float impulsePa = Math.Clamp(MathF.Sqrt(monolith.AcousticPowerWatts) * 1.85f, 0.06f, 44.0f);
                    _volumetricAcoustics.InjectImpulse(gx, gy, gz, impulsePa);
                }
            }

            if (refreshLabels)
            {
                string watchMark = monolith.MonolithId == _inspectedObsidianMonolithId ? " [ATTUNED]" : string.Empty;
                string anchorTag = monolith.IsAnchoredInStone != 0 ? "BEDROCK-SEATED" : "LOOSE-BASE";
                label.Position = new GVector3(0.0f, (monolith.HeightMeters + 1.35f), 0.0f);
                label.Text =
                    $"OBSIDIAN TUNING MONOLITH #{monolith.MonolithId} [{monolith.OperationalState} | {monolith.StrikeMode}]{watchMark}\n" +
                    $"Pitch={monolith.ActiveExcitationFreqHz:F1}Hz (f0={monolith.FundamentalFreqHz:F1}Hz x{monolith.OvertoneRatio:F1}) | Q={monolith.QualityFactorQ:F1} | {anchorTag}\n" +
                    $"Wave={monolith.StandingWaveAmplitude01:P0} SPL={monolith.SoundPressureLevelDb:F1}dB ({monolith.AcousticPowerWatts:F2}W) | Vol={monolith.CavernVolumeFactor01:P0}\n" +
                    $"Shattered={monolith.ShatteredStalactiteCount} (Stress={monolith.StalactiteStressAccum01:P0}) | OreVeins={monolith.CoupledOreVeinsCount} ({monolith.OreRingingIntensity01:P0}) | Chorus={monolith.ChorusClarity01:P0}";
            }
        }

        // M2: Acoustic Ore-Vein Ringing Beacons
        for (int v = 0; v < ObsidianTuningMonolithEngine.MaxOreVeinNodes; v++)
        {
            bool activeVein = v < snap.OreVeinCount && snap.OreVeins[v].IsActive != 0;
            if (!activeVein)
            {
                if (_monolithOreBeacons[v] != null) _monolithOreBeacons[v]!.Visible = false;
                continue;
            }

            ref readonly ObsidianOreVeinResonanceNode ore = ref snap.OreVeins[v];
            EnsureObsidianOreVeinVisual(v);

            MeshInstance3D beacon = _monolithOreBeacons[v]!;
            ShaderMaterial oreMat = _monolithOreMaterials[v]!;
            beacon.Visible = true;
            beacon.GlobalPosition = new GVector3(ore.WorldPosition.X, ore.WorldPosition.Y, ore.WorldPosition.Z);
            float pulseScale = 0.22f + (0.28f * ore.RingingIntensity01 * (0.75f + (0.25f * MathF.Sin((simTimeSec * 9.0f) + v))));
            beacon.Scale = new GVector3(pulseScale, pulseScale * 1.45f, pulseScale);
            beacon.Rotation = new GVector3(0.0f, simTimeSec * 1.8f + v, 0.0f);

            GColor oreTint = ore.IsGemOrCrystal != 0
                ? new GColor(0.55f, 0.94f, 1.00f)
                : new GColor(1.00f, 0.76f, 0.28f);
            oreMat.SetShaderParameter(ApparatusUniforms.Get("u_wave_amp01"), ore.RingingIntensity01);
            oreMat.SetShaderParameter(ApparatusUniforms.Get("u_clarity"), 0.45f + ore.RingingIntensity01);
            oreMat.SetShaderParameter(ApparatusUniforms.Get("u_halo_tint"), oreTint);
            oreMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (v * 0.3f));
        }

        // M2: Sympathetic Rune-Spire Chorus Arcs
        for (int c = 0; c < ObsidianTuningMonolithEngine.MaxChorusLinks; c++)
        {
            bool activeLink = c < snap.ChorusLinkCount && snap.ChorusLinks[c].IsActive != 0;
            if (!activeLink)
            {
                if (_monolithChorusArcs[c] != null) _monolithChorusArcs[c]!.Visible = false;
                continue;
            }

            ref readonly RuneSpireChorusLink link = ref snap.ChorusLinks[c];
            EnsureObsidianChorusLinkVisual(c);

            MeshInstance3D arcMesh = _monolithChorusArcs[c]!;
            ShaderMaterial arcMat = _monolithChorusMaterials[c]!;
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

            float thickness = 0.045f + (0.075f * link.ChorusClarity01);
            var basis = new Basis(right * thickness, up * thickness, dir * dist);
            arcMesh.Transform = new Transform3D(basis, origin);

            GColor chorusTint = link.HasRockOcclusion
                ? new GColor(0.95f, 0.56f, 0.30f)
                : new GColor(0.72f, 0.58f, 1.00f);
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_wave_amp01"), Math.Clamp(link.CoupledGainWatts * 0.25f, 0.2f, 1.0f));
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_clarity"), 0.35f + (1.15f * link.ChorusClarity01));
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_halo_tint"), chorusTint);
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + link.PhaseErrorRad);
        }
    }

    public string BuildObsidianTuningMonolithsDebugLine()
    {
        ObsidianTuningMonolithSnapshot snap = LatestObsidianTuningMonolithSnapshot;
        if (!snap.Initialized) return "Obsidian Tuning Monoliths: Offline";
        CoreMonolithFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Obsidian Monoliths: {f.ActiveMonolithCount} (Resonating:{f.ResonatingCount} Shatter:{f.ShatteringCount} OreRing:{f.OreRingingCount} Chorus:{f.ActiveChorusLinkCount}) | " +
            $"MeanQ={f.MeanQualityFactorQ:F1} | Amp={f.MeanStandingAmplitude01:P0} | Peak={f.PeakSoundPressureLevelDb:F1}dB ({f.TotalAcousticPowerWatts:F2}W) | " +
            $"ShatteredStalactites={f.TotalShatteredStalactites} OreVeins={f.ActiveOreVeinCount} [/tuningmonolith]");
    }

    public bool HandleObsidianTuningMonolithCommand(string[] args)
    {
        if (args.Length == 0) return false;
        string sub = args.Length > 1 ? args[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#c8b6ff]{BuildObsidianTuningMonolithsDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralObsidianMonolithAnchor(_cameraController.HeroPosition.X + 4.0f, _cameraController.HeroPosition.Z + 4.0f)
                    : ResolveProceduralObsidianMonolithAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z - 5.0f);
                float heightM = args.Length >= 3 && float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedH)
                    ? parsedH
                    : ObsidianTuningMonolithEngine.DefaultHeightMeters;
                float trimHz = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedTrim)
                    ? parsedTrim
                    : 0.0f;
                byte flutes = args.Length >= 5 && byte.TryParse(args[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte parsedFlutes)
                    ? parsedFlutes
                    : ObsidianTuningMonolithEngine.DefaultFluteCount;
                _pendingObsidianMonolithRequests.Enqueue(new ObsidianMonolithCommandRequest(
                    ObsidianMonolithCommandKind.Spawn, 0u, p, ObsidianMalletStrikeMode.FundamentalStrike, false, heightM, trimHz, flutes));
                _commandChat?.AddLogMessage($"[color=#c8b6ff]Queued fluted obsidian tuning monolith (H={heightM:F2}m, Trim={trimHz:+0.0;-0.0;0.0}Hz, Flutes={flutes}).[/color]");
                return true;
            }

            case "strike":
            {
                uint mid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedObsidianMonolithId;
                float intensity = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedInt)
                    ? parsedInt
                    : 0.95f;
                ObsidianMalletStrikeMode mode = args.Length >= 5
                    ? ParseObsidianStrikeMode(args[4].ToLowerInvariant())
                    : ObsidianMalletStrikeMode.FundamentalStrike;
                _pendingObsidianMonolithRequests.Enqueue(new ObsidianMonolithCommandRequest(
                    ObsidianMonolithCommandKind.Strike, mid, SVector3.Zero, mode, args.Length >= 5, intensity, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#c8b6ff]Queued bronze mallet strike (intensity={intensity:F2}) on obsidian monolith #{mid}.[/color]");
                return true;
            }

            case "mode":
            {
                uint mid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedObsidianMonolithId;
                string modeArg = args.Length >= 4 ? args[3].ToLowerInvariant() : "fundamental";
                ObsidianMalletStrikeMode mode = ParseObsidianStrikeMode(modeArg);
                _pendingObsidianMonolithRequests.Enqueue(new ObsidianMonolithCommandRequest(
                    ObsidianMonolithCommandKind.SetMode, mid, SVector3.Zero, mode, false, 0.0f, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#c8b6ff]Queued strike mode [{mode}] on obsidian monolith #{mid}.[/color]");
                return true;
            }

            case "tune":
            {
                uint mid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedObsidianMonolithId;
                float trimHz = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedTrim)
                    ? parsedTrim
                    : 0.0f;
                float heightM = args.Length >= 5 && float.TryParse(args[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedH)
                    ? parsedH
                    : -1.0f;
                _pendingObsidianMonolithRequests.Enqueue(new ObsidianMonolithCommandRequest(
                    ObsidianMonolithCommandKind.Tune, mid, SVector3.Zero, ObsidianMalletStrikeMode.FundamentalStrike, false, trimHz, heightM, 0.0f));
                _commandChat?.AddLogMessage($"[color=#c8b6ff]Queued tuning trim ({trimHz:+0.0;-0.0;0.0}Hz) on obsidian monolith #{mid}.[/color]");
                return true;
            }

            case "mute":
            {
                uint mid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedObsidianMonolithId;
                bool muted = args.Length < 4 || args[3].ToLowerInvariant() is "on" or "true" or "1" or "mute";
                _pendingObsidianMonolithRequests.Enqueue(new ObsidianMonolithCommandRequest(
                    ObsidianMonolithCommandKind.Mute, mid, SVector3.Zero, ObsidianMalletStrikeMode.DampedMute, muted, 0.0f, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#c8b6ff]Queued leather damper {(muted ? "MUTE" : "UNMUTE")} on obsidian monolith #{mid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedObsidianMonolithId;
                _inspectedObsidianMonolithId = targetId;
                ObsidianTuningMonolithSnapshot snap = LatestObsidianTuningMonolithSnapshot;
                if (TryFindObsidianMonolithInSnapshot(snap, targetId, out ObsidianMonolithNode monolith))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#c8b6ff]Obsidian Monolith #{monolith.MonolithId} [{monolith.OperationalState} | {monolith.StrikeMode}] " +
                        $"H={monolith.HeightMeters:F2}m Flutes={monolith.FluteCount} | f0={monolith.FundamentalFreqHz:F1}Hz (x{monolith.OvertoneRatio:F1}) Q={monolith.QualityFactorQ:F1} | " +
                        $"Wave={monolith.StandingWaveAmplitude01:P0} SPL={monolith.SoundPressureLevelDb:F1}dB ({monolith.AcousticPowerWatts:F2}W) | " +
                        $"Shattered={monolith.ShatteredStalactiteCount} OreVeins={monolith.CoupledOreVeinsCount} Chorus={monolith.ChorusClarity01:P0}[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Obsidian tuning monolith #{targetId} not found.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingObsidianMonolithRequests.Enqueue(new ObsidianMonolithCommandRequest(
                    ObsidianMonolithCommandKind.Reset, 0u, SVector3.Zero, ObsidianMalletStrikeMode.Dormant, false, 0.0f, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued obsidian tuning monoliths reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /tuningmonolith [status|spawn [h_m] [trim_hz] [flutes]|strike [id] [int] [mode]|mode [id] [fundamental|overtone|mute|chorus|dormant]|tune [id] [trim_hz] [h_m]|mute [id] [on|off]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindObsidianMonolithInSnapshot(
        ObsidianTuningMonolithSnapshot snap,
        uint monolithId,
        out ObsidianMonolithNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.MonolithCount, snap.Monoliths.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Monoliths[i].IsActive != 0 && snap.Monoliths[i].MonolithId == monolithId)
                {
                    found = snap.Monoliths[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyObsidianMonolithCommandLocked(ObsidianMonolithCommandRequest req)
    {
        if (_obsidianMonolithEngine == null) return;
        switch (req.Kind)
        {
            case ObsidianMonolithCommandKind.Spawn:
            {
                uint id = _obsidianMonolithEngine.RegisterMonolith(
                    req.Position,
                    facingYawRad: 0.0f,
                    heightMeters: req.FloatA,
                    tineWidthMeters: ObsidianTuningMonolithEngine.DefaultTineWidthMeters,
                    tineGapMeters: ObsidianTuningMonolithEngine.DefaultTineGapMeters,
                    fluteCount: (byte)Math.Clamp((int)MathF.Round(req.FloatC), 3, 12),
                    temperingTrimHz: req.FloatB,
                    strikeMode: req.StrikeMode,
                    signalRangeMeters: ObsidianTuningMonolithEngine.DefaultSignalRangeMeters);
                if (id != 0u)
                {
                    _inspectedObsidianMonolithId = id;
                    _obsidianMonolithEngine.StrikeMonolith(id, 0.85f, req.StrikeMode);
                }
                break;
            }
            case ObsidianMonolithCommandKind.Strike:
                _obsidianMonolithEngine.StrikeMonolith(req.MonolithId, req.FloatA, req.BoolArg ? req.StrikeMode : null);
                break;
            case ObsidianMonolithCommandKind.SetMode:
                _obsidianMonolithEngine.SetStrikeMode(req.MonolithId, req.StrikeMode);
                break;
            case ObsidianMonolithCommandKind.Tune:
                _obsidianMonolithEngine.TuneMonolith(req.MonolithId, req.FloatA, req.FloatB);
                break;
            case ObsidianMonolithCommandKind.Mute:
                _obsidianMonolithEngine.SetDampingMute(req.MonolithId, req.BoolArg);
                break;
            case ObsidianMonolithCommandKind.Reset:
                _obsidianMonolithEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralObsidianMonolithAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private static ObsidianMalletStrikeMode ParseObsidianStrikeMode(string token) => token switch
    {
        "overtone" or "harmonic" or "shatter" => ObsidianMalletStrikeMode.HarmonicOvertone,
        "mute" or "damp" or "damped" => ObsidianMalletStrikeMode.DampedMute,
        "chorus" or "sustain" or "spire" => ObsidianMalletStrikeMode.ChorusSustain,
        "dormant" or "off" or "stop" => ObsidianMalletStrikeMode.Dormant,
        _ => ObsidianMalletStrikeMode.FundamentalStrike
    };

    private static GColor SelectMonolithStateTint(
        ObsidianMonolithOperationalState state,
        ObsidianMalletStrikeMode mode)
    {
        if (state == ObsidianMonolithOperationalState.FloodedDamped) return new GColor(0.28f, 0.50f, 0.72f);
        if (state == ObsidianMonolithOperationalState.DetunedCracked) return new GColor(0.88f, 0.34f, 0.24f);
        if (state == ObsidianMonolithOperationalState.HarmonicShatter) return new GColor(1.00f, 0.52f, 0.24f);
        if (state == ObsidianMonolithOperationalState.OreVeinRinging) return new GColor(1.00f, 0.80f, 0.30f);
        if (state == ObsidianMonolithOperationalState.RuneChorusLocked) return new GColor(0.72f, 0.58f, 1.00f);

        return mode switch
        {
            ObsidianMalletStrikeMode.HarmonicOvertone => new GColor(1.00f, 0.58f, 0.30f),
            ObsidianMalletStrikeMode.ChorusSustain => new GColor(0.72f, 0.58f, 1.00f),
            ObsidianMalletStrikeMode.DampedMute => new GColor(0.42f, 0.40f, 0.48f),
            ObsidianMalletStrikeMode.Dormant => new GColor(0.32f, 0.30f, 0.38f),
            _ => new GColor(0.56f, 0.86f, 1.00f)
        };
    }
}
