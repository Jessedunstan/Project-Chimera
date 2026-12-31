using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreOrganFrame = Chimera.Core.Physics.BasaltBellowsOrganSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="BasaltBellowsOrganEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> basalt windchests, articulated pleated bellows, 7-rank
/// tuned basalt reed pipes with glowing labial mouths, and inter-organ cavern signal chorus arcs
/// using procedural bump-mapped <see cref="ShaderMaterial"/>s (<c>cull_back</c>,
/// <c>depth_draw_opaque</c>, <c>CastShadow = On</c>), injects acoustic pressure pulses into
/// <see cref="VolumetricAcousticWaveEngine"/> on the main thread, displays per-organ
/// <see cref="Label3D"/> telemetry, exposes an F3 debug line, and handles
/// <c>/bellowsorgan [status|spawn|chord|stops|pump|tune|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum BasaltOrganCommandKind : byte
    {
        Spawn = 0,
        TriggerChord = 1,
        SetStops = 2,
        SetPumpDrive = 3,
        TunePitch = 4,
        Reset = 5
    }

    private readonly record struct BasaltOrganCommandRequest(
        BasaltOrganCommandKind Kind,
        uint OrganId,
        SVector3 Position,
        BasaltOrganChordMode ChordMode,
        BasaltOrganStopRank Stops,
        float FloatA,
        float FloatB);

    private readonly object _basaltOrganLock = new();
    private BasaltBellowsOrganEngine? _basaltOrganEngine;
    private readonly BasaltBellowsOrganSnapshot _basaltOrganFallbackSnapshot = new();
    private readonly ConcurrentQueue<BasaltOrganCommandRequest> _pendingBasaltOrganRequests = new();
    private bool _basaltOrganInitialized;
    private uint _inspectedBasaltOrganId = 1u;

    private Node3D? _basaltOrganRoot;
    private ArrayMesh? _basaltWindchestMesh;
    private ArrayMesh? _basaltBellowsMesh;
    private ArrayMesh? _basaltReedPipeMesh;
    private ArrayMesh? _basaltChorusArcMesh;

    private readonly ShaderMaterial?[] _basaltWindchestMaterials = new ShaderMaterial?[BasaltBellowsOrganEngine.MaxOrgans];
    private readonly ShaderMaterial?[] _basaltBellowsMaterials = new ShaderMaterial?[BasaltBellowsOrganEngine.MaxOrgans];
    private readonly ShaderMaterial?[] _basaltPipeMaterials = new ShaderMaterial?[BasaltBellowsOrganEngine.MaxOrgans];
    private readonly ShaderMaterial?[] _basaltChorusMaterials = new ShaderMaterial?[BasaltBellowsOrganEngine.MaxChorusLinks];

    private readonly Node3D?[] _basaltOrganRoots = new Node3D?[BasaltBellowsOrganEngine.MaxOrgans];
    private readonly MeshInstance3D?[] _basaltWindchestMeshes = new MeshInstance3D?[BasaltBellowsOrganEngine.MaxOrgans];
    private readonly MeshInstance3D?[] _basaltLeftBellowsMeshes = new MeshInstance3D?[BasaltBellowsOrganEngine.MaxOrgans];
    private readonly MeshInstance3D?[] _basaltRightBellowsMeshes = new MeshInstance3D?[BasaltBellowsOrganEngine.MaxOrgans];
    private readonly MeshInstance3D?[,] _basaltPipeMeshes = new MeshInstance3D?[BasaltBellowsOrganEngine.MaxOrgans, BasaltBellowsOrganEngine.PipesPerOrgan];
    private readonly Label3D?[] _basaltOrganLabels = new Label3D?[BasaltBellowsOrganEngine.MaxOrgans];
    private readonly MeshInstance3D?[] _basaltChorusLinkMeshes = new MeshInstance3D?[BasaltBellowsOrganEngine.MaxChorusLinks];

    private ulong _lastBasaltLabelRefreshTick = ulong.MaxValue;
    private ulong _lastBasaltAcousticInjectTick = ulong.MaxValue;
    private uint _lastBasaltInspectedRenderId = uint.MaxValue;

    public DoubleBufferedSnapshot<BasaltBellowsOrganSnapshot>? BasaltBellowsOrganSnapshotBuffer =>
        _basaltOrganEngine?.SnapshotBuffer;

    public BasaltBellowsOrganSnapshot LatestBasaltBellowsOrganSnapshot =>
        _basaltOrganEngine?.SnapshotBuffer.Current ?? _basaltOrganFallbackSnapshot;

    public void InitBasaltBellowsOrgans()
    {
        SVector3 anchorForgeOrgan = ResolveProceduralBasaltOrganAnchor(
            _shelterCenterPos.X + 7.5f,
            _shelterCenterPos.Z - 9.0f);
        SVector3 anchorWardOrgan = ResolveProceduralBasaltOrganAnchor(
            _shelterCenterPos.X - 9.5f,
            _shelterCenterPos.Z - 11.5f);

        lock (_basaltOrganLock)
        {
            _basaltOrganEngine ??= new BasaltBellowsOrganEngine();
            _basaltOrganEngine.Reset();
            _basaltOrganEngine.AttachFluxBus(_causalFluxBus);
            _basaltOrganEngine.AttachUnifiedField(_unifiedPotentialField);
            _basaltOrganEngine.SetAcousticGridAnchor(new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            uint idForge = _basaltOrganEngine.RegisterOrgan(
                anchorForgeOrgan,
                facingYawRad: 0.35f,
                fundamentalFreqHz: 110.0f,
                enabledStops: BasaltOrganStopRank.PrincipalDiapason8 |
                              BasaltOrganStopRank.ForgeOctave4 |
                              BasaltOrganStopRank.QuicksilverTwelfth,
                chordMode: BasaltOrganChordMode.ForgeDraftChorus,
                initialPressurePa: 1080.0f,
                signalRangeMeters: 28.0f);

            _basaltOrganEngine.RegisterOrgan(
                anchorWardOrgan,
                facingYawRad: -0.45f,
                fundamentalFreqHz: 55.0f,
                enabledStops: BasaltOrganStopRank.SubBassBourdon16 |
                              BasaltOrganStopRank.PrincipalDiapason8 |
                              BasaltOrganStopRank.EmberFifteenth2,
                chordMode: BasaltOrganChordMode.BeastWardingBass,
                initialPressurePa: 1220.0f,
                signalRangeMeters: 32.0f);

            if (idForge != 0u) _inspectedBasaltOrganId = idForge;

            _basaltOrganEngine.Step(0UL, _voxelWorld, _unifiedPotentialField, acousticEngine: null, _causalFluxBus);
            _basaltOrganInitialized = true;
        }
    }

    public void StepBasaltBellowsOrgansInWorker(ulong microTick)
    {
        if (!_basaltOrganInitialized)
        {
            InitBasaltBellowsOrgans();
        }

        lock (_basaltOrganLock)
        {
            if (_basaltOrganEngine == null) return;

            while (_pendingBasaltOrganRequests.TryDequeue(out BasaltOrganCommandRequest req))
            {
                ApplyBasaltOrganCommandLocked(req);
            }

            _basaltOrganEngine.UpdateSimulation(
                microTick,
                BasaltBellowsOrganEngine.FixedDeltaTime,
                _voxelWorld,
                _unifiedPotentialField,
                acousticEngine: null,
                _causalFluxBus);
        }
    }

    public void RenderBasaltBellowsOrgans()
    {
        BasaltBellowsOrganSnapshot snap = LatestBasaltBellowsOrganSnapshot;
        if (!snap.Initialized) return;

        EnsureBasaltOrganVisualRoot();
        if (_basaltOrganRoot == null ||
            _basaltWindchestMesh == null ||
            _basaltBellowsMesh == null ||
            _basaltReedPipeMesh == null ||
            _basaltChorusArcMesh == null)
        {
            return;
        }

        _basaltOrganRoot.Visible = !_isPaused && snap.OrganCount > 0;
        if (!_basaltOrganRoot.Visible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * BasaltBellowsOrganEngine.FixedDeltaTime;
        bool refreshLabels = _lastBasaltLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastBasaltLabelRefreshTick >= 15UL ||
                             _lastBasaltInspectedRenderId != _inspectedBasaltOrganId;
        if (refreshLabels)
        {
            _lastBasaltLabelRefreshTick = tick;
            _lastBasaltInspectedRenderId = _inspectedBasaltOrganId;
        }

        bool injectAcousticsThisFrame = _volumetricAcoustics != null &&
                                        (_lastBasaltAcousticInjectTick == ulong.MaxValue ||
                                         tick - _lastBasaltAcousticInjectTick >= 6UL);
        if (injectAcousticsThisFrame)
        {
            _lastBasaltAcousticInjectTick = tick;
        }

        for (int i = 0; i < BasaltBellowsOrganEngine.MaxOrgans; i++)
        {
            bool active = i < snap.OrganCount && snap.Organs[i].IsActive != 0;
            if (!active)
            {
                if (_basaltOrganRoots[i] != null) _basaltOrganRoots[i]!.Visible = false;
                continue;
            }

            ref readonly BasaltBellowsOrganNode organ = ref snap.Organs[i];
            EnsureBasaltOrganVisual(i);

            Node3D organRoot = _basaltOrganRoots[i]!;
            MeshInstance3D leftBellows = _basaltLeftBellowsMeshes[i]!;
            MeshInstance3D rightBellows = _basaltRightBellowsMeshes[i]!;
            ShaderMaterial chestMat = _basaltWindchestMaterials[i]!;
            ShaderMaterial bellowsMat = _basaltBellowsMaterials[i]!;
            ShaderMaterial pipeMat = _basaltPipeMaterials[i]!;
            Label3D label = _basaltOrganLabels[i]!;

            organRoot.Visible = true;
            organRoot.GlobalPosition = new GVector3(organ.Position.X, organ.Position.Y, organ.Position.Z);
            organRoot.Rotation = new GVector3(0.0f, organ.FacingYawRad, 0.0f);

            float heat01 = Math.Clamp((organ.MagmaDraftTempK - BasaltBellowsOrganEngine.AmbientCavernTempK) / 720.0f, 0.0f, 1.0f);
            float pressure01 = Math.Clamp(organ.WindchestPressurePa / BasaltBellowsOrganEngine.ReliefValvePressurePa, 0.0f, 1.0f);
            GColor chordTint = SelectBasaltOrganChordTint(organ.OperationalState, organ.ChordMode);

            chestMat.SetShaderParameter(ApparatusUniforms.Get("u_magma_heat01"), heat01);
            chestMat.SetShaderParameter(ApparatusUniforms.Get("u_pressure01"), pressure01);
            chestMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            // Twin pleated bellows animate out-of-phase to keep continuous windchest pressure
            float leftScaleY = 0.55f + (0.65f * organ.BellowsCompression01);
            float rightScaleY = 0.55f + (0.65f * (1.0f - organ.BellowsCompression01 * 0.75f));
            leftBellows.Scale = new GVector3(1.0f, leftScaleY, 1.0f);
            leftBellows.Rotation = new GVector3(0.0f, 0.0f, (organ.BellowsCompression01 - 0.5f) * 0.14f);
            rightBellows.Scale = new GVector3(1.0f, rightScaleY, 1.0f);
            rightBellows.Rotation = new GVector3(0.0f, 0.0f, -(organ.BellowsCompression01 - 0.5f) * 0.14f);

            bellowsMat.SetShaderParameter(ApparatusUniforms.Get("u_compression01"), organ.BellowsCompression01);
            bellowsMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), heat01);

            pipeMat.SetShaderParameter(ApparatusUniforms.Get("u_reed_amp01"), organ.ReedVibrationAmplitude01);
            pipeMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), heat01);
            pipeMat.SetShaderParameter(ApparatusUniforms.Get("u_chord_tint"), chordTint);
            pipeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (organ.OrganId * 0.5f));

            // 7 stepped basalt reed pipes respond to pressure and harmonic reed vibration
            for (int p = 0; p < BasaltBellowsOrganEngine.PipesPerOrgan; p++)
            {
                MeshInstance3D pipe = _basaltPipeMeshes[i, p]!;
                int distFromCenter = Math.Abs(p - 3);
                float baseHeight = 2.95f - (distFromCenter * 0.44f);
                float baseRadiusScale = 1.18f - (distFromCenter * 0.14f);
                float flutter = organ.IsSounding
                    ? 1.0f + (0.045f * organ.ReedVibrationAmplitude01 * MathF.Sin((simTimeSec * 18.0f) + (p * 1.1f)))
                    : 1.0f;
                float swell = 1.0f + (0.035f * organ.ReedVibrationAmplitude01);
                pipe.Scale = new GVector3(baseRadiusScale * swell, baseHeight * flutter, baseRadiusScale * swell);
            }

            // Main-thread thread-safe acoustic impulse injection into VolumetricAcousticWaveEngine
            if (injectAcousticsThisFrame && organ.IsSounding && organ.AcousticPowerWatts > 0.01f && _volumetricAcoustics != null)
            {
                int gx = (int)MathF.Floor(organ.Position.X) - (int)_shelterCenterPos.X + (_volumetricAcoustics.DimX / 2);
                int gy = (int)MathF.Floor(organ.Position.Y + 1.5f) - (int)_shelterCenterPos.Y + (_volumetricAcoustics.DimY / 2);
                int gz = (int)MathF.Floor(organ.Position.Z) - (int)_shelterCenterPos.Z + (_volumetricAcoustics.DimZ / 2);
                if (gx >= 0 && gx < _volumetricAcoustics.DimX &&
                    gy >= 0 && gy < _volumetricAcoustics.DimY &&
                    gz >= 0 && gz < _volumetricAcoustics.DimZ)
                {
                    float impulsePa = Math.Clamp(MathF.Sqrt(organ.AcousticPowerWatts) * 1.35f, 0.05f, 40.0f);
                    _volumetricAcoustics.InjectImpulse(gx, gy, gz, impulsePa);
                }
            }

            if (refreshLabels)
            {
                string inspectTag = organ.OrganId == _inspectedBasaltOrganId ? " [INSPECTED]" : string.Empty;
                string ventTag = organ.HasMagmaVentNearby != 0 ? "MAGMA-DRAFT" : "CAVERN-AIR";
                label.Position = new GVector3(0.0f, 4.15f, 0.0f);
                label.Text =
                    $"BASALT BELLOWS ORGAN #{organ.OrganId} [{organ.OperationalState} | {organ.ChordMode}]{inspectTag}\n" +
                    $"Chest={organ.WindchestPressurePa:F0}Pa | {ventTag}={organ.MagmaDraftTempK:F0}K ({organ.MagmaDraftTempC:F0}C) | Updraft={organ.MagmaUpdraftVelocityMps:F1}m/s\n" +
                    $"Pitch={organ.FundamentalFreqHz:F1}Hz | SPL={organ.SoundPressureLevelDb:F1}dB | Power={organ.AcousticPowerWatts:F2}W\n" +
                    $"Stops={FormatBasaltStopRankSummary(organ.EnabledStops)} | Ward={organ.TotalBeastWardImpulseNs:F1}Ns";
            }
        }

        for (int c = 0; c < BasaltBellowsOrganEngine.MaxChorusLinks; c++)
        {
            bool activeLink = c < snap.ChorusLinkCount && snap.ChorusLinks[c].IsActive != 0;
            if (!activeLink)
            {
                if (_basaltChorusLinkMeshes[c] != null) _basaltChorusLinkMeshes[c]!.Visible = false;
                continue;
            }

            ref readonly BasaltSignalChorusLink link = ref snap.ChorusLinks[c];
            EnsureBasaltChorusLinkVisual(c);

            MeshInstance3D arcMesh = _basaltChorusLinkMeshes[c]!;
            ShaderMaterial arcMat = _basaltChorusMaterials[c]!;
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

            float thickness = 0.05f + (0.07f * link.ResonanceClarity01);
            var basis = new Basis(right * thickness, up * thickness, dir * dist);
            arcMesh.Transform = new Transform3D(basis, origin);

            GColor linkTint = link.HasRockOcclusion
                ? new GColor(0.95f, 0.45f, 0.24f)
                : new GColor(1.00f, 0.68f, 0.28f);
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_chorus_tint"), linkTint);
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_clarity"), 0.35f + (1.25f * link.ResonanceClarity01));
            arcMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + link.PhaseOffsetRad);
        }
    }

    public string BuildBasaltBellowsOrgansDebugLine()
    {
        BasaltBellowsOrganSnapshot snap = LatestBasaltBellowsOrganSnapshot;
        if (!snap.Initialized) return "Basalt Bellows Organs: Offline";
        CoreOrganFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Basalt Bellows Organs: {f.ActiveOrganCount} (Sounding:{f.SoundingOrganCount} Warding:{f.BeastWardingCount} ChorusArcs:{f.ActiveChorusLinkCount}) | " +
            $"Chest={f.MeanWindchestPressurePa:F0}Pa | Draft={f.MeanMagmaDraftTempK:F0}K | Peak={f.PeakSoundLevelDb:F1}dB | " +
            $"Power={f.TotalAcousticPowerWatts:F2}W | Ward={f.TotalBeastWardImpulseNs:F1}Ns [/bellowsorgan]");
    }

    public bool TryHandleBasaltBellowsCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#ffbe7a]{BuildBasaltBellowsOrgansDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralBasaltOrganAnchor(_cameraController.HeroPosition.X + 3.5f, _cameraController.HeroPosition.Z + 3.5f)
                    : ResolveProceduralBasaltOrganAnchor(_shelterCenterPos.X + 8.5f, _shelterCenterPos.Z - 9.5f);
                float freqHz = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFreq)
                    ? parsedFreq
                    : BasaltBellowsOrganEngine.DefaultFundamentalHz;
                float rangeM = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedRange)
                    ? parsedRange
                    : BasaltBellowsOrganEngine.DefaultSignalRangeMeters;
                _pendingBasaltOrganRequests.Enqueue(new BasaltOrganCommandRequest(
                    BasaltOrganCommandKind.Spawn, 0u, p, BasaltOrganChordMode.ForgeDraftChorus, BasaltBellowsOrganEngine.DefaultStops, freqHz, rangeM));
                _commandChat?.AddLogMessage($"[color=#ffbe7a]Queued basalt bellows organ assembly (pitch={freqHz:F1}Hz, reach={rangeM:F1}m).[/color]");
                return true;
            }

            case "chord":
            {
                uint oid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltOrganId;
                string modeArg = parts.Length >= 4 ? parts[3].ToLowerInvariant() : "forge";
                BasaltOrganChordMode mode = ParseBasaltChordMode(modeArg);
                float intensity = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedInt)
                    ? parsedInt
                    : 1.0f;
                float duration = parts.Length >= 6 && float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedDur)
                    ? parsedDur
                    : 8.0f;
                _pendingBasaltOrganRequests.Enqueue(new BasaltOrganCommandRequest(
                    BasaltOrganCommandKind.TriggerChord, oid, SVector3.Zero, mode, BasaltOrganStopRank.None, intensity, duration));
                _commandChat?.AddLogMessage($"[color=#ffbe7a]Queued {mode} chord on basalt organ #{oid} (intensity={intensity:P0}, {duration:F1}s).[/color]");
                return true;
            }

            case "stops":
            {
                uint oid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltOrganId;
                string rankArg = parts.Length >= 4 ? parts[3].ToLowerInvariant() : "all";
                BasaltOrganStopRank stops = ParseBasaltStopRanks(rankArg);
                _pendingBasaltOrganRequests.Enqueue(new BasaltOrganCommandRequest(
                    BasaltOrganCommandKind.SetStops, oid, SVector3.Zero, BasaltOrganChordMode.Dormant, stops, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffbe7a]Queued pipe stops [{FormatBasaltStopRankSummary(stops)}] on basalt organ #{oid}.[/color]");
                return true;
            }

            case "pump":
            {
                uint oid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltOrganId;
                float drive = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedDrive)
                    ? parsedDrive
                    : 0.90f;
                _pendingBasaltOrganRequests.Enqueue(new BasaltOrganCommandRequest(
                    BasaltOrganCommandKind.SetPumpDrive, oid, SVector3.Zero, BasaltOrganChordMode.Dormant, BasaltOrganStopRank.None, drive, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffbe7a]Queued bellows pump drive ({drive:P0}) on basalt organ #{oid}.[/color]");
                return true;
            }

            case "tune":
            {
                uint oid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltOrganId;
                float freqHz = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFreq)
                    ? parsedFreq
                    : BasaltBellowsOrganEngine.DefaultFundamentalHz;
                _pendingBasaltOrganRequests.Enqueue(new BasaltOrganCommandRequest(
                    BasaltOrganCommandKind.TunePitch, oid, SVector3.Zero, BasaltOrganChordMode.Dormant, BasaltOrganStopRank.None, freqHz, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffbe7a]Queued reed-pipe tuning ({freqHz:F1}Hz) on basalt organ #{oid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBasaltOrganId;
                _inspectedBasaltOrganId = targetId;
                BasaltBellowsOrganSnapshot snap = LatestBasaltBellowsOrganSnapshot;
                if (TryFindBasaltOrganInSnapshot(snap, targetId, out BasaltBellowsOrganNode organ))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#ffbe7a]Basalt Organ #{organ.OrganId} [{organ.OperationalState} | {organ.ChordMode}] " +
                        $"Chest={organ.WindchestPressurePa:F0}Pa | Vol={organ.BellowsVolumeM3:F2}/{organ.BellowsCapacityM3:F2}m3 | " +
                        $"Draft={organ.MagmaDraftTempK:F0}K ({organ.MagmaUpdraftVelocityMps:F1}m/s) | Pitch={organ.FundamentalFreqHz:F1}Hz | " +
                        $"SPL={organ.SoundPressureLevelDb:F1}dB ({organ.AcousticPowerWatts:F2}W) | Stops={FormatBasaltStopRankSummary(organ.EnabledStops)} | " +
                        $"Ward={organ.TotalBeastWardImpulseNs:F2}Ns[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Basalt bellows organ #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingBasaltOrganRequests.Enqueue(new BasaltOrganCommandRequest(
                    BasaltOrganCommandKind.Reset, 0u, SVector3.Zero, BasaltOrganChordMode.Dormant, BasaltOrganStopRank.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued basalt bellows organs reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /bellowsorgan [status|spawn [freqHz] [reach_m]|chord [id] [forge|ward|fanfare|magma|dormant] [int] [dur_s]|stops [id] [all|bass|forge|fanfare|none]|pump [id] [drive01]|tune [id] [freqHz]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindBasaltOrganInSnapshot(
        BasaltBellowsOrganSnapshot snap,
        uint organId,
        out BasaltBellowsOrganNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.OrganCount, snap.Organs.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Organs[i].IsActive != 0 && snap.Organs[i].OrganId == organId)
                {
                    found = snap.Organs[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyBasaltOrganCommandLocked(BasaltOrganCommandRequest req)
    {
        if (_basaltOrganEngine == null) return;
        switch (req.Kind)
        {
            case BasaltOrganCommandKind.Spawn:
            {
                uint id = _basaltOrganEngine.RegisterOrgan(
                    req.Position,
                    facingYawRad: 0.0f,
                    fundamentalFreqHz: req.FloatA,
                    enabledStops: req.Stops,
                    chordMode: req.ChordMode,
                    initialPressurePa: 1050.0f,
                    signalRangeMeters: req.FloatB);
                if (id != 0u) _inspectedBasaltOrganId = id;
                break;
            }
            case BasaltOrganCommandKind.TriggerChord:
                _basaltOrganEngine.TriggerChord(req.OrganId, req.ChordMode, req.FloatA, req.FloatB);
                break;
            case BasaltOrganCommandKind.SetStops:
                _basaltOrganEngine.SetPipeStops(req.OrganId, req.Stops);
                break;
            case BasaltOrganCommandKind.SetPumpDrive:
                _basaltOrganEngine.SetManualBellowsDrive(req.OrganId, req.FloatA);
                break;
            case BasaltOrganCommandKind.TunePitch:
                _basaltOrganEngine.TuneOrganPitch(req.OrganId, req.FloatA);
                break;
            case BasaltOrganCommandKind.Reset:
                _basaltOrganEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralBasaltOrganAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private static BasaltOrganChordMode ParseBasaltChordMode(string token) => token switch
    {
        "ward" or "bass" or "beastward" => BasaltOrganChordMode.BeastWardingBass,
        "fanfare" or "signal" or "chorus" => BasaltOrganChordMode.CavernSignalFanfare,
        "magma" or "hymn" or "surge" => BasaltOrganChordMode.MagmaSurgeHymn,
        "dormant" or "off" or "silent" => BasaltOrganChordMode.Dormant,
        _ => BasaltOrganChordMode.ForgeDraftChorus
    };

    private static BasaltOrganStopRank ParseBasaltStopRanks(string token)
    {
        if (byte.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte mask))
        {
            return (BasaltOrganStopRank)(mask & (byte)BasaltOrganStopRank.AllStops);
        }

        return token switch
        {
            "none" or "off" => BasaltOrganStopRank.None,
            "bass" or "bourdon" => BasaltOrganStopRank.SubBassBourdon16 | BasaltOrganStopRank.PrincipalDiapason8,
            "forge" => BasaltOrganStopRank.PrincipalDiapason8 | BasaltOrganStopRank.ForgeOctave4 | BasaltOrganStopRank.QuicksilverTwelfth,
            "fanfare" => BasaltOrganStopRank.PrincipalDiapason8 | BasaltOrganStopRank.QuicksilverTwelfth | BasaltOrganStopRank.EmberFifteenth2,
            _ => BasaltOrganStopRank.AllStops
        };
    }

    private static string FormatBasaltStopRankSummary(BasaltOrganStopRank stops)
    {
        if (stops == BasaltOrganStopRank.None) return "None";
        if (stops == BasaltOrganStopRank.AllStops) return "Full-Chorus";
        return string.Concat(
            (stops & BasaltOrganStopRank.SubBassBourdon16) != 0 ? "16'" : string.Empty,
            (stops & BasaltOrganStopRank.PrincipalDiapason8) != 0 ? "8'" : string.Empty,
            (stops & BasaltOrganStopRank.ForgeOctave4) != 0 ? "4'" : string.Empty,
            (stops & BasaltOrganStopRank.QuicksilverTwelfth) != 0 ? "2â…”'" : string.Empty,
            (stops & BasaltOrganStopRank.EmberFifteenth2) != 0 ? "2'" : string.Empty);
    }

    private static GColor SelectBasaltOrganChordTint(
        BasaltOrganOperationalState state,
        BasaltOrganChordMode mode)
    {
        if (state == BasaltOrganOperationalState.ChokedOrFlooded) return new GColor(0.32f, 0.46f, 0.66f);
        if (state == BasaltOrganOperationalState.Silent) return new GColor(0.28f, 0.24f, 0.26f);

        return mode switch
        {
            BasaltOrganChordMode.BeastWardingBass => new GColor(0.98f, 0.34f, 0.22f),
            BasaltOrganChordMode.CavernSignalFanfare => new GColor(1.00f, 0.78f, 0.32f),
            BasaltOrganChordMode.MagmaSurgeHymn => new GColor(1.00f, 0.46f, 0.14f),
            BasaltOrganChordMode.ForgeDraftChorus => new GColor(0.96f, 0.60f, 0.24f),
            _ => new GColor(0.55f, 0.48f, 0.42f)
        };
    }
}
