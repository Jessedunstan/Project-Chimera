using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreHammerFrame = Chimera.Core.Physics.RuneforgeSteamHammerSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="RuneforgeSteamHammerEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> twin-arch steam hammers, pressurized boiler-rune cylinders,
/// animated drop-tup rams, glowing forging ingots with <see cref="OmniLight3D"/> blackbody illumination
/// and <c>heat_wave_distortion.gdshader</c> convection shells, ballistic quenched slag scale chips,
/// subterranean forge-exhaust steam plumes, and anvil-shock cavern ringing halos using procedural
/// bump-mapped <see cref="ShaderMaterial"/>s (<c>cull_back</c>, <c>depth_draw_opaque</c>,
/// <c>CastShadow = On</c>), injects anvil-shock acoustic impulses into
/// <see cref="VolumetricAcousticWaveEngine"/>, displays per-hammer <see cref="Label3D"/> readouts,
/// and handles <c>/steamhammer [status|spawn|strike|cycle|valve|ingot|quench|boiler|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum RuneforgeHammerCommandKind : byte
    {
        Spawn = 0,
        Strike = 1,
        SetCycle = 2,
        SetValve = 3,
        LoadIngot = 4,
        Quench = 5,
        StokeBoiler = 6,
        Reset = 7
    }

    private readonly record struct RuneforgeHammerCommandRequest(
        RuneforgeHammerCommandKind Kind,
        uint HammerId,
        SVector3 Position,
        RuneforgeHammerCycleMode CycleMode,
        RuneforgeIngotAlloy Alloy,
        float FloatA,
        float FloatB);

    private readonly object _runeforgeHammerLock = new();
    private RuneforgeSteamHammerEngine? _runeforgeHammerEngine;
    private readonly RuneforgeSteamHammerSnapshot _runeforgeHammerFallbackSnapshot = new();
    private readonly ConcurrentQueue<RuneforgeHammerCommandRequest> _pendingRuneforgeHammerRequests = new();
    private bool _runeforgeHammerInitialized;
    private uint _inspectedRuneforgeHammerId = 1u;

    private Node3D? _runeforgeHammerRoot;
    private ArrayMesh? _hammerFrameAnvilMesh;
    private ArrayMesh? _hammerBoilerCylinderMesh;
    private ArrayMesh? _hammerDropTupMesh;
    private ArrayMesh? _hammerIngotMesh;
    private ArrayMesh? _hammerShockHaloMesh;
    private ArrayMesh? _hammerSteamPlumeMesh;
    private ArrayMesh? _hammerSlagChipMesh;
    private ArrayMesh? _hammerHeatShimmerShellMesh;
    private Shader? _runeforgeHeatWaveShader;

    private readonly ShaderMaterial?[] _hammerFrameMaterials = new ShaderMaterial?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly ShaderMaterial?[] _hammerBoilerMaterials = new ShaderMaterial?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly ShaderMaterial?[] _hammerIngotMaterials = new ShaderMaterial?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly ShaderMaterial?[] _hammerHaloMaterials = new ShaderMaterial?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly ShaderMaterial?[] _hammerHeatWaveMaterials = new ShaderMaterial?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly ShaderMaterial?[] _hammerPlumeMaterials = new ShaderMaterial?[RuneforgeSteamHammerEngine.MaxSteamPlumes];
    private readonly ShaderMaterial?[] _hammerSlagMaterials = new ShaderMaterial?[RuneforgeSteamHammerEngine.MaxSlagScales];

    private readonly Node3D?[] _hammerRoots = new Node3D?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly MeshInstance3D?[] _hammerFrameMeshes = new MeshInstance3D?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly MeshInstance3D?[] _hammerBoilerMeshes = new MeshInstance3D?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly MeshInstance3D?[] _hammerTupMeshes = new MeshInstance3D?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly MeshInstance3D?[] _hammerIngotMeshes = new MeshInstance3D?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly MeshInstance3D?[] _hammerHaloMeshes = new MeshInstance3D?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly MeshInstance3D?[] _hammerHeatWaveMeshes = new MeshInstance3D?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly OmniLight3D?[] _hammerIngotLights = new OmniLight3D?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly Label3D?[] _hammerLabels = new Label3D?[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly MeshInstance3D?[] _hammerPlumeMeshes = new MeshInstance3D?[RuneforgeSteamHammerEngine.MaxSteamPlumes];
    private readonly MeshInstance3D?[] _hammerSlagMeshes = new MeshInstance3D?[RuneforgeSteamHammerEngine.MaxSlagScales];

    private ulong _lastHammerLabelRefreshTick = ulong.MaxValue;
    private ulong _lastHammerAcousticInjectTick = ulong.MaxValue;
    private uint _lastHammerInspectedRenderId = uint.MaxValue;

    private const float HammerLabelDistSq = 32.0f * 32.0f;
    private const float HammerNearDistSq = 48.0f * 48.0f;
    private const float HammerFarDistSq = 96.0f * 96.0f;

    private struct RuneforgeHammerLabelKey : IEquatable<RuneforgeHammerLabelKey>
    {
        public uint HammerId;
        public int State;
        public int CycleMode;
        public bool Inspected;
        public bool Anchored;
        public int BoilerTempK;
        public int BoilerPressureKPa;
        public int BoilerWaterKgX10;
        public int ValvePct;
        public int TupMassKg;
        public int StrokeCm;
        public int LastMomentum;
        public int LastEnergyKjX10;
        public uint ImpactCount;
        public int IngotAlloy;
        public int IngotTempK;
        public int ForgePct;
        public int SlagShedX100;
        public int SplDbX10;

        public readonly bool Equals(RuneforgeHammerLabelKey o) =>
            HammerId == o.HammerId && State == o.State && CycleMode == o.CycleMode &&
            Inspected == o.Inspected && Anchored == o.Anchored &&
            BoilerTempK == o.BoilerTempK && BoilerPressureKPa == o.BoilerPressureKPa &&
            BoilerWaterKgX10 == o.BoilerWaterKgX10 && ValvePct == o.ValvePct &&
            TupMassKg == o.TupMassKg && StrokeCm == o.StrokeCm &&
            LastMomentum == o.LastMomentum && LastEnergyKjX10 == o.LastEnergyKjX10 &&
            ImpactCount == o.ImpactCount && IngotAlloy == o.IngotAlloy &&
            IngotTempK == o.IngotTempK && ForgePct == o.ForgePct &&
            SlagShedX100 == o.SlagShedX100 && SplDbX10 == o.SplDbX10;
    }

    private struct RuneforgeHammerRenderCache
    {
        public bool HasRendered;
        public byte LastLodTier;
        public GVector3 RootPos;
        public float RootYaw;
        public float TupY;
        public float IngotFlatten;
        public float IngotWiden;
        public bool IngotPosSet;
        public bool HeatTintSet;
        public GVector3 HaloScale;
        public float HaloYaw;
        public bool LabelPosSet;
        public bool HasLabelKey;
        public RuneforgeHammerLabelKey LabelKey;
    }

    private struct RuneforgePlumeRenderCache
    {
        public bool HasRendered;
        public GVector3 Origin;
        public GVector3 Scale;
        public float IsQuench;
    }

    private struct RuneforgeSlagRenderCache
    {
        public bool HasRendered;
        public GVector3 Pos;
        public GVector3 Rot;
        public GVector3 Scale;
        public float Quenched;
    }

    private readonly RuneforgeHammerRenderCache[] _hammerRenderCaches = new RuneforgeHammerRenderCache[RuneforgeSteamHammerEngine.MaxHammers];
    private readonly RuneforgePlumeRenderCache[] _hammerPlumeCaches = new RuneforgePlumeRenderCache[RuneforgeSteamHammerEngine.MaxSteamPlumes];
    private readonly RuneforgeSlagRenderCache[] _hammerSlagCaches = new RuneforgeSlagRenderCache[RuneforgeSteamHammerEngine.MaxSlagScales];

    private static bool HammerVecNear(in GVector3 a, in GVector3 b, float eps = 1e-4f) =>
        MathF.Abs(a.X - b.X) <= eps && MathF.Abs(a.Y - b.Y) <= eps && MathF.Abs(a.Z - b.Z) <= eps;

    public DoubleBufferedSnapshot<RuneforgeSteamHammerSnapshot>? RuneforgeSteamHammerSnapshotBuffer =>
        _runeforgeHammerEngine?.SnapshotBuffer;

    public RuneforgeSteamHammerSnapshot LatestRuneforgeSteamHammerSnapshot =>
        _runeforgeHammerEngine?.SnapshotBuffer.Current ?? _runeforgeHammerFallbackSnapshot;

    public void InitRuneforgeSteamHammers()
    {
        SVector3 anchorPrime = ResolveProceduralRuneforgeHammerAnchor(
            _shelterCenterPos.X - 11.5f,
            _shelterCenterPos.Z + 6.5f);
        SVector3 anchorTwin = ResolveProceduralRuneforgeHammerAnchor(
            _shelterCenterPos.X - 15.5f,
            _shelterCenterPos.Z + 3.5f);

        lock (_runeforgeHammerLock)
        {
            _runeforgeHammerEngine ??= new RuneforgeSteamHammerEngine();
            _runeforgeHammerEngine.Reset();
            _runeforgeHammerEngine.AttachFluxBus(_causalFluxBus);
            _runeforgeHammerEngine.AttachUnifiedField(_unifiedPotentialField);
            _runeforgeHammerEngine.AttachDfThermodynamics(
                _workOrderDfThermo,
                new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));
            _runeforgeHammerEngine.SetAcousticGridAnchor(
                new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            uint idPrime = _runeforgeHammerEngine.RegisterHammer(
                anchorPrime,
                facingYawRad: 0.45f,
                tupMassKg: 480.0f,
                boilerRuneHeatWatts: 42000.0f,
                initialBoilerTempK: 475.0f,
                initialBoilerWaterKg: 105.0f,
                steamValveOpen01: 0.85f,
                ingotAlloy: RuneforgeIngotAlloy.RunicSteel,
                initialIngotTempK: 1340.0f,
                cycleMode: RuneforgeHammerCycleMode.AutoForging);

            _runeforgeHammerEngine.RegisterHammer(
                anchorTwin,
                facingYawRad: 0.85f,
                tupMassKg: 620.0f,
                boilerRuneHeatWatts: 48000.0f,
                initialBoilerTempK: 505.0f,
                initialBoilerWaterKg: 112.0f,
                steamValveOpen01: 0.90f,
                ingotAlloy: RuneforgeIngotAlloy.MithrilAlloy,
                initialIngotTempK: 1410.0f,
                cycleMode: RuneforgeHammerCycleMode.QuenchCycle);

            if (idPrime != 0u) _inspectedRuneforgeHammerId = idPrime;

            _runeforgeHammerEngine.Step(
                0UL,
                _voxelWorld,
                _unifiedPotentialField,
                _workOrderDfThermo,
                acousticEngine: null,
                _causalFluxBus);
            _runeforgeHammerInitialized = true;
        }
    }

    public void StepRuneforgeSteamHammers(ulong tick)
    {
        if (!_runeforgeHammerInitialized)
        {
            InitRuneforgeSteamHammers();
        }

        lock (_runeforgeHammerLock)
        {
            if (_runeforgeHammerEngine == null) return;

            while (_pendingRuneforgeHammerRequests.TryDequeue(out RuneforgeHammerCommandRequest req))
            {
                ApplyRuneforgeHammerCommandLocked(req);
            }

            _runeforgeHammerEngine.Step(
                tick,
                _voxelWorld,
                _unifiedPotentialField,
                _workOrderDfThermo,
                acousticEngine: null,
                _causalFluxBus);
        }
    }

    public void RenderRuneforgeSteamHammers()
    {
        RuneforgeSteamHammerSnapshot snap = LatestRuneforgeSteamHammerSnapshot;
        if (!snap.Initialized) return;

        EnsureRuneforgeHammerVisualRoot();
        if (_runeforgeHammerRoot == null ||
            _hammerFrameAnvilMesh == null ||
            _hammerBoilerCylinderMesh == null ||
            _hammerDropTupMesh == null ||
            _hammerIngotMesh == null ||
            _hammerShockHaloMesh == null ||
            _hammerSteamPlumeMesh == null ||
            _hammerSlagChipMesh == null)
        {
            return;
        }

        bool wantRootVisible = !_isPaused && snap.HammerCount > 0;
        if (_runeforgeHammerRoot.Visible != wantRootVisible)
        {
            _runeforgeHammerRoot.Visible = wantRootVisible;
        }
        if (!wantRootVisible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * RuneforgeSteamHammerEngine.FixedDeltaTime;
        bool refreshLabels = _lastHammerLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastHammerLabelRefreshTick >= 15UL ||
                             _lastHammerInspectedRenderId != _inspectedRuneforgeHammerId;
        if (refreshLabels)
        {
            _lastHammerLabelRefreshTick = tick;
            _lastHammerInspectedRenderId = _inspectedRuneforgeHammerId;
        }

        bool injectAcousticsThisFrame = _volumetricAcoustics != null &&
                                        (_lastHammerAcousticInjectTick == ulong.MaxValue ||
                                         tick - _lastHammerAcousticInjectTick >= 5UL);
        if (injectAcousticsThisFrame)
        {
            _lastHammerAcousticInjectTick = tick;
        }

        GVector3 camPos = (_cameraController?.Camera is { } cam && GodotObject.IsInstanceValid(cam) && cam.IsInsideTree())
            ? cam.GlobalPosition
            : (_cameraController?.HeroPosition ?? GVector3.Zero);

        for (int i = 0; i < RuneforgeSteamHammerEngine.MaxHammers; i++)
        {
            bool active = i < snap.HammerCount && snap.Hammers[i].IsActive != 0;
            if (!active)
            {
                if (_hammerRoots[i] != null && _hammerRoots[i]!.Visible)
                {
                    _hammerRoots[i]!.Visible = false;
                }
                _hammerRenderCaches[i].HasRendered = false;
                _hammerRenderCaches[i].HasLabelKey = false;
                continue;
            }

            ref readonly RuneforgeHammerNode hammer = ref snap.Hammers[i];
            ref RuneforgeHammerRenderCache cache = ref _hammerRenderCaches[i];

            // Inject anvil-shock acoustic waves into VolumetricAcousticWaveEngine on main thread regardless of visual LOD
            if (injectAcousticsThisFrame && hammer.AcousticPowerWatts > 0.08f && _volumetricAcoustics != null)
            {
                int gx = (int)MathF.Floor(hammer.Position.X) - (int)_shelterCenterPos.X + (_volumetricAcoustics.DimX / 2);
                int gy = (int)MathF.Floor(hammer.Position.Y + 1.05f) - (int)_shelterCenterPos.Y + (_volumetricAcoustics.DimY / 2);
                int gz = (int)MathF.Floor(hammer.Position.Z) - (int)_shelterCenterPos.Z + (_volumetricAcoustics.DimZ / 2);
                if (gx >= 0 && gx < _volumetricAcoustics.DimX &&
                    gy >= 0 && gy < _volumetricAcoustics.DimY &&
                    gz >= 0 && gz < _volumetricAcoustics.DimZ)
                {
                    float impulsePa = Math.Clamp(MathF.Sqrt(hammer.AcousticPowerWatts) * 2.2f, 0.1f, 48.0f);
                    _volumetricAcoustics.InjectImpulse(gx, gy, gz, impulsePa);
                }
            }

            GVector3 worldPos = new GVector3(hammer.Position.X, hammer.Position.Y, hammer.Position.Z);
            float distSq = worldPos.DistanceSquaredTo(camPos);
            byte lodTier = distSq <= HammerNearDistSq ? (byte)0 : (distSq <= HammerFarDistSq ? (byte)1 : (byte)2);

            bool shouldUpdateVisuals = !cache.HasRendered ||
                                       lodTier != cache.LastLodTier ||
                                       lodTier == 0 ||
                                       (lodTier == 1 && ((tick + (ulong)i) & 7UL) == 0UL) ||
                                       (lodTier == 2 && ((tick + (ulong)i) % 12UL) == 0UL);
            if (!shouldUpdateVisuals)
            {
                continue;
            }

            EnsureRuneforgeHammerVisual(i);

            Node3D root = _hammerRoots[i]!;
            MeshInstance3D tupMesh = _hammerTupMeshes[i]!;
            MeshInstance3D ingotMesh = _hammerIngotMeshes[i]!;
            MeshInstance3D haloMesh = _hammerHaloMeshes[i]!;
            MeshInstance3D? heatMesh = _hammerHeatWaveMeshes[i];
            OmniLight3D ingotLight = _hammerIngotLights[i]!;
            ShaderMaterial frameMat = _hammerFrameMaterials[i]!;
            ShaderMaterial boilerMat = _hammerBoilerMaterials[i]!;
            ShaderMaterial ingotMat = _hammerIngotMaterials[i]!;
            ShaderMaterial haloMat = _hammerHaloMaterials[i]!;
            ShaderMaterial? heatMat = _hammerHeatWaveMaterials[i];
            Label3D label = _hammerLabels[i]!;

            if (!root.Visible) root.Visible = true;
            if (!cache.HasRendered || !HammerVecNear(cache.RootPos, worldPos))
            {
                root.GlobalPosition = worldPos;
                cache.RootPos = worldPos;
            }
            if (!cache.HasRendered || MathF.Abs(cache.RootYaw - hammer.FacingYawRad) > 1e-4f)
            {
                root.Rotation = new GVector3(0.0f, hammer.FacingYawRad, 0.0f);
                cache.RootYaw = hammer.FacingYawRad;
            }

            float boilerHeat01 = Math.Clamp(
                (hammer.BoilerTempK - RuneforgeSteamHammerEngine.AmbientCavernTempK) / 310.0f,
                0.0f,
                1.0f);
            float pressure01 = Math.Clamp(
                (hammer.BoilerPressureKPa - RuneforgeSteamHammerEngine.AtmosphericPressureKPa) /
                (RuneforgeSteamHammerEngine.MaxBoilerPressureKPa - RuneforgeSteamHammerEngine.AtmosphericPressureKPa),
                0.0f,
                1.0f);
            float ring01 = Math.Clamp(hammer.AnvilRingAmplitude01, 0.0f, 1.0f);
            float glow01 = Math.Clamp(hammer.IngotGlow01, 0.0f, 1.0f);

            // Drop-tup translates vertically along cylinder piston guide (anvil die top at Y=1.02m)
            float tupBaseY = 1.18f + hammer.PistonStrokeMeters;
            if (!cache.HasRendered || MathF.Abs(cache.TupY - tupBaseY) > 1e-4f)
            {
                tupMesh.Position = new GVector3(0.0f, tupBaseY, 0.0f);
                cache.TupY = tupBaseY;
            }

            frameMat.SetShaderParameter(ApparatusUniforms.Get("u_anvil_ring01"), ring01);
            frameMat.SetShaderParameter(ApparatusUniforms.Get("u_quench01"), hammer.QuenchSteamIntensity01);
            frameMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (hammer.HammerId * 0.35f));

            boilerMat.SetShaderParameter(ApparatusUniforms.Get("u_pressure01"), pressure01);
            boilerMat.SetShaderParameter(ApparatusUniforms.Get("u_boiler_heat01"), boilerHeat01);
            boilerMat.SetShaderParameter(ApparatusUniforms.Get("u_valve01"), hammer.SteamValveOpen01);
            boilerMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (hammer.HammerId * 0.5f));

            // Glowing ingot blank flattens & widens gently as ForgingProgress01 advances
            bool hasIngot = hammer.IngotAlloy != RuneforgeIngotAlloy.None && hammer.IngotMassKg > 0.05f;
            if (ingotMesh.Visible != hasIngot) ingotMesh.Visible = hasIngot;
            if (hasIngot)
            {
                float flatten = 1.0f - (0.34f * hammer.ForgingProgress01);
                float widen = 1.0f + (0.28f * hammer.ForgingProgress01);
                if (!cache.IngotPosSet)
                {
                    ingotMesh.Position = new GVector3(0.0f, 1.01f, 0.0f);
                    cache.IngotPosSet = true;
                }
                if (!cache.HasRendered || MathF.Abs(cache.IngotFlatten - flatten) > 1e-4f || MathF.Abs(cache.IngotWiden - widen) > 1e-4f)
                {
                    ingotMesh.Scale = new GVector3(widen, flatten, widen);
                    cache.IngotFlatten = flatten;
                    cache.IngotWiden = widen;
                }

                float scaleCrust01 = Math.Clamp(hammer.OxideScaleMassKg / 0.55f, 0.0f, 1.0f);
                ingotMat.SetShaderParameter(ApparatusUniforms.Get("u_ingot_heat01"), glow01);
                ingotMat.SetShaderParameter(ApparatusUniforms.Get("u_scale_crust01"), scaleCrust01);
                ingotMat.SetShaderParameter(ApparatusUniforms.Get("u_quench01"), hammer.QuenchSteamIntensity01);
                ingotMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (hammer.HammerId * 0.25f));
            }

            // Pooled glowing ingot OmniLight3D (REQ-VIS-05) - culled beyond 96m
            float lightIntensity = (lodTier < 2 && hasIngot) ? glow01 : 0.0f;
            bool wantLight = lightIntensity > 0.04f;
            if (ingotLight.Visible != wantLight) ingotLight.Visible = wantLight;
            if (wantLight)
            {
                float flicker = 0.92f + (0.08f * MathF.Sin((simTimeSec * 14.0f) + hammer.HammerId));
                GColor cherry = new GColor(1.00f, 0.26f, 0.06f);
                GColor whiteYellow = new GColor(1.00f, 0.84f, 0.44f);
                ingotLight.LightColor = cherry.Lerp(whiteYellow, lightIntensity);
                ingotLight.LightEnergy = (0.45f + (2.65f * lightIntensity) + (1.20f * ring01)) * flicker;
            }

            // Heat-wave convection refraction shell (REQ-VIS-05) - culled beyond 96m
            if (heatMesh != null && heatMat != null)
            {
                float heatActivity = lodTier < 2 ? MathF.Max(glow01, MathF.Max(boilerHeat01 * 0.65f, hammer.QuenchSteamIntensity01)) : 0.0f;
                bool wantHeat = heatActivity > 0.12f;
                if (heatMesh.Visible != wantHeat) heatMesh.Visible = wantHeat;
                if (wantHeat)
                {
                    heatMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (hammer.HammerId * 0.7f));
                    heatMat.SetShaderParameter(ApparatusUniforms.Get("u_heat_intensity"), Math.Clamp(heatActivity * 1.35f, 0.25f, 2.2f));
                    if (!cache.HeatTintSet)
                    {
                        heatMat.SetShaderParameter(ApparatusUniforms.Get("u_tint_warm"), new GColor(1.00f, 0.60f, 0.22f, 1.0f));
                        cache.HeatTintSet = true;
                    }
                }
            }

            // Anvil-shock cavern ringing halo - culled beyond 96m
            bool wantHalo = lodTier < 2 && ring01 > 0.03f;
            if (haloMesh.Visible != wantHalo) haloMesh.Visible = wantHalo;
            if (wantHalo)
            {
                float haloExpand = 1.0f + ((1.0f - ring01) * 0.85f) + (0.18f * MathF.Sin(hammer.AnvilRingPhaseRad));
                GVector3 haloScale = new GVector3(haloExpand, 1.0f + (0.25f * ring01), haloExpand);
                if (!cache.HasRendered || !HammerVecNear(cache.HaloScale, haloScale))
                {
                    haloMesh.Scale = haloScale;
                    cache.HaloScale = haloScale;
                }
                float haloYaw = simTimeSec * 1.4f;
                if (!cache.HasRendered || MathF.Abs(cache.HaloYaw - haloYaw) > 1e-4f)
                {
                    haloMesh.Rotation = new GVector3(0.0f, haloYaw, 0.0f);
                    cache.HaloYaw = haloYaw;
                }
                haloMat.SetShaderParameter(ApparatusUniforms.Get("u_ring_amp01"), ring01);
                haloMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + hammer.AnvilRingPhaseRad);
            }

            bool nearForLabel = distSq <= HammerLabelDistSq;
            if (label.Visible != nearForLabel)
            {
                label.Visible = nearForLabel;
            }
            if (nearForLabel && (refreshLabels || !cache.HasLabelKey))
            {
                if (!cache.LabelPosSet)
                {
                    label.Position = new GVector3(0.0f, 4.35f, 0.0f);
                    cache.LabelPosSet = true;
                }
                RuneforgeHammerLabelKey nextKey = new()
                {
                    HammerId = hammer.HammerId,
                    State = (int)hammer.OperationalState,
                    CycleMode = (int)hammer.CycleMode,
                    Inspected = hammer.HammerId == _inspectedRuneforgeHammerId,
                    Anchored = hammer.IsAnchoredInStone != 0,
                    BoilerTempK = (int)MathF.Round(hammer.BoilerTempK),
                    BoilerPressureKPa = (int)MathF.Round(hammer.BoilerPressureKPa),
                    BoilerWaterKgX10 = (int)MathF.Round(hammer.BoilerWaterKg * 10.0f),
                    ValvePct = (int)MathF.Round(hammer.SteamValveOpen01 * 100.0f),
                    TupMassKg = (int)MathF.Round(hammer.TupMassKg),
                    StrokeCm = (int)MathF.Round(hammer.PistonStrokeMeters * 100.0f),
                    LastMomentum = (int)MathF.Round(hammer.LastImpactMomentumKgMps),
                    LastEnergyKjX10 = (int)MathF.Round(hammer.LastImpactEnergyJ * 0.01f),
                    ImpactCount = (uint)hammer.TotalImpactCount,
                    IngotAlloy = (int)hammer.IngotAlloy,
                    IngotTempK = (int)MathF.Round(hammer.IngotTempK),
                    ForgePct = (int)MathF.Round(hammer.ForgingProgress01 * 100.0f),
                    SlagShedX100 = (int)MathF.Round(hammer.TotalSlagScaleShedKg * 100.0f),
                    SplDbX10 = (int)MathF.Round(hammer.AnvilSoundPressureLevelDb * 10.0f)
                };
                if (!cache.HasLabelKey || !cache.LabelKey.Equals(nextKey))
                {
                    cache.LabelKey = nextKey;
                    cache.HasLabelKey = true;
                    string inspectTag = nextKey.Inspected ? " [INSPECTED]" : string.Empty;
                    string anchorTag = nextKey.Anchored ? "BEDROCK-SEATED" : "LOOSE-BED";
                    label.Text =
                        $"RUNEFORGE STEAM HAMMER #{hammer.HammerId} [{hammer.OperationalState} | {hammer.CycleMode}]{inspectTag}\n" +
                        $"Boiler={hammer.BoilerTempK:F0}K ({hammer.BoilerPressureKPa:F0}kPa) | Water={hammer.BoilerWaterKg:F1}kg | Valve={hammer.SteamValveOpen01:P0} | {anchorTag}\n" +
                        $"Tup={hammer.TupMassKg:F0}kg Stroke={hammer.PistonStrokeMeters:F2}m | LastBlow={hammer.LastImpactMomentumKgMps:F0}kg*m/s ({hammer.LastImpactEnergyJ * 0.001f:F1}kJ) | Blows={hammer.TotalImpactCount}\n" +
                        $"Ingot={hammer.IngotAlloy} {hammer.IngotTempK:F0}K ({hammer.ForgingProgress01:P0}) | SlagShed={hammer.TotalSlagScaleShedKg:F2}kg | AnvilSPL={hammer.AnvilSoundPressureLevelDb:F1}dB";
                }
            }

            cache.HasRendered = true;
            cache.LastLodTier = lodTier;
        }

        // Subterranean forge-exhaust & quench-flash steam plumes
        for (int p = 0; p < RuneforgeSteamHammerEngine.MaxSteamPlumes; p++)
        {
            bool activePlume = p < snap.PlumeCount && snap.Plumes[p].IsActive != 0;
            if (!activePlume)
            {
                if (_hammerPlumeMeshes[p] != null && _hammerPlumeMeshes[p]!.Visible)
                {
                    _hammerPlumeMeshes[p]!.Visible = false;
                }
                _hammerPlumeCaches[p].HasRendered = false;
                continue;
            }

            ref readonly RuneforgeSteamPlumeNode plume = ref snap.Plumes[p];
            GVector3 origin = new GVector3(plume.Origin.X, plume.Origin.Y, plume.Origin.Z);
            float distSq = origin.DistanceSquaredTo(camPos);
            if (distSq > HammerFarDistSq)
            {
                if (_hammerPlumeMeshes[p] != null && _hammerPlumeMeshes[p]!.Visible)
                {
                    _hammerPlumeMeshes[p]!.Visible = false;
                }
                _hammerPlumeCaches[p].HasRendered = false;
                continue;
            }

            ref RuneforgePlumeRenderCache pCache = ref _hammerPlumeCaches[p];
            if (distSq > HammerNearDistSq && pCache.HasRendered && ((tick + (ulong)p) & 7UL) != 0UL)
            {
                continue;
            }

            EnsureRuneforgePlumeVisual(p);

            MeshInstance3D plumeMesh = _hammerPlumeMeshes[p]!;
            ShaderMaterial plumeMat = _hammerPlumeMaterials[p]!;
            if (!plumeMesh.Visible) plumeMesh.Visible = true;

            float height = MathF.Max(0.45f, plume.Apex.Y - plume.Origin.Y);
            float radius = MathF.Max(0.24f, plume.RadiusMeters);
            GVector3 scale = new GVector3(radius, height, radius);
            if (!pCache.HasRendered || !HammerVecNear(pCache.Origin, origin))
            {
                plumeMesh.GlobalPosition = origin;
                pCache.Origin = origin;
            }
            if (!pCache.HasRendered || !HammerVecNear(pCache.Scale, scale))
            {
                plumeMesh.Scale = scale;
                pCache.Scale = scale;
            }

            float isQuench = plume.IsQuenchFlash != 0 ? 1.0f : 0.0f;
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_steam01"), plume.SteamDensity01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), plume.HeatIntensity01);
            if (!pCache.HasRendered || MathF.Abs(pCache.IsQuench - isQuench) > 1e-4f)
            {
                plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_is_quench"), isQuench);
                pCache.IsQuench = isQuench;
            }
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (p * 0.45f));
            pCache.HasRendered = true;
        }

        // Ballistic quenched slag scale chips
        for (int s = 0; s < RuneforgeSteamHammerEngine.MaxSlagScales; s++)
        {
            bool activeSlag = s < snap.SlagScaleCount && snap.SlagScales[s].IsActive != 0;
            if (!activeSlag)
            {
                if (_hammerSlagMeshes[s] != null && _hammerSlagMeshes[s]!.Visible)
                {
                    _hammerSlagMeshes[s]!.Visible = false;
                }
                _hammerSlagCaches[s].HasRendered = false;
                continue;
            }

            ref readonly RuneforgeSlagScaleNode slag = ref snap.SlagScales[s];
            GVector3 pos = new GVector3(slag.Position.X, slag.Position.Y, slag.Position.Z);
            float distSq = pos.DistanceSquaredTo(camPos);
            if (distSq > HammerFarDistSq)
            {
                if (_hammerSlagMeshes[s] != null && _hammerSlagMeshes[s]!.Visible)
                {
                    _hammerSlagMeshes[s]!.Visible = false;
                }
                _hammerSlagCaches[s].HasRendered = false;
                continue;
            }

            ref RuneforgeSlagRenderCache sCache = ref _hammerSlagCaches[s];
            if (distSq > HammerNearDistSq && sCache.HasRendered && ((tick + (ulong)s) & 7UL) != 0UL)
            {
                continue;
            }

            EnsureRuneforgeSlagVisual(s);

            MeshInstance3D slagMesh = _hammerSlagMeshes[s]!;
            ShaderMaterial slagMat = _hammerSlagMaterials[s]!;
            if (!slagMesh.Visible) slagMesh.Visible = true;

            GVector3 rot = new GVector3(slag.AgeSec * 5.2f + s, slag.AgeSec * 3.8f, s * 0.7f);
            float chipScale = 0.07f + Math.Clamp(slag.MassKg * 0.35f, 0.0f, 0.08f);
            GVector3 scale = new GVector3(chipScale, chipScale * 0.45f, chipScale);

            if (!sCache.HasRendered || !HammerVecNear(sCache.Pos, pos))
            {
                slagMesh.GlobalPosition = pos;
                sCache.Pos = pos;
            }
            if (!sCache.HasRendered || !HammerVecNear(sCache.Rot, rot))
            {
                slagMesh.Rotation = rot;
                sCache.Rot = rot;
            }
            if (!sCache.HasRendered || !HammerVecNear(sCache.Scale, scale))
            {
                slagMesh.Scale = scale;
                sCache.Scale = scale;
            }

            float slagGlow01 = Math.Clamp((slag.TempK - 650.0f) / 680.0f, 0.0f, 1.0f);
            float quenched = slag.IsQuenched != 0 ? 1.0f : 0.0f;
            slagMat.SetShaderParameter(ApparatusUniforms.Get("u_slag_heat01"), slagGlow01);
            if (!sCache.HasRendered || MathF.Abs(sCache.Quenched - quenched) > 1e-4f)
            {
                slagMat.SetShaderParameter(ApparatusUniforms.Get("u_quenched"), quenched);
                sCache.Quenched = quenched;
            }
            sCache.HasRendered = true;
        }
    }

    public string BuildRuneforgeSteamHammersDebugLine()
    {
        RuneforgeSteamHammerSnapshot snap = LatestRuneforgeSteamHammerSnapshot;
        if (!snap.Initialized) return "Runeforge Steam Hammers: Dormant";
        CoreHammerFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Runeforge Steam Hammers: {f.ActiveHammerCount} (Strike:{f.StrikingHammerCount} Ring:{f.RingingHammerCount} Plumes:{f.ActivePlumeCount} SlagChips:{f.ActiveSlagScaleCount}) | " +
            $"BoilerMean={f.MeanBoilerPressureKPa:F0}kPa Peak={f.PeakBoilerPressureKPa:F0}kPa | IngotMean={f.MeanIngotTempK:F0}K | " +
            $"Blows={f.TotalImpactCount} Ingots={f.TotalCompletedIngots} Slag={f.TotalSlagScaleShedKg:F2}kg PeakSPL={f.PeakAnvilSplDb:F1}dB [/steamhammer]");
    }

    public bool TryHandleRuneforgeSteamHammerCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;

        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/steamhammer" && verb != "steamhammer") return false;

        if (!_runeforgeHammerInitialized)
        {
            InitRuneforgeSteamHammers();
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#ffbc75]{BuildRuneforgeSteamHammersDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralRuneforgeHammerAnchor(_cameraController.HeroPosition.X - 3.5f, _cameraController.HeroPosition.Z + 3.5f)
                    : ResolveProceduralRuneforgeHammerAnchor(_shelterCenterPos.X - 11.5f, _shelterCenterPos.Z + 6.5f);
                float tupKg = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedTup)
                    ? parsedTup
                    : RuneforgeSteamHammerEngine.DefaultTupMassKg;
                float heatW = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedHeat)
                    ? parsedHeat
                    : RuneforgeSteamHammerEngine.DefaultBoilerRuneHeatWatts;
                _pendingRuneforgeHammerRequests.Enqueue(new RuneforgeHammerCommandRequest(
                    RuneforgeHammerCommandKind.Spawn, 0u, p, RuneforgeHammerCycleMode.AutoForging, RuneforgeIngotAlloy.RunicSteel, tupKg, heatW));
                _commandChat?.AddLogMessage($"[color=#ffbc75]Queued Runeforge Steam Hammer erection (Tup={tupKg:F0}kg, BoilerRune={heatW * 0.001f:F1}kW).[/color]");
                return true;
            }

            case "strike":
            {
                uint hid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedRuneforgeHammerId;
                float boost = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedBoost)
                    ? parsedBoost
                    : 1.0f;
                _pendingRuneforgeHammerRequests.Enqueue(new RuneforgeHammerCommandRequest(
                    RuneforgeHammerCommandKind.Strike, hid, SVector3.Zero, RuneforgeHammerCycleMode.SingleBlow, RuneforgeIngotAlloy.None, boost, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffbc75]Queued single heavy drop-tup blow (valve={boost:P0}) on steam hammer #{hid}.[/color]");
                return true;
            }

            case "cycle":
            {
                uint hid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedRuneforgeHammerId;
                RuneforgeHammerCycleMode mode = parts.Length >= 4 ? ParseHammerCycleMode(parts[3]) : RuneforgeHammerCycleMode.AutoForging;
                _pendingRuneforgeHammerRequests.Enqueue(new RuneforgeHammerCommandRequest(
                    RuneforgeHammerCommandKind.SetCycle, hid, SVector3.Zero, mode, RuneforgeIngotAlloy.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffbc75]Queued cycle mode [{mode}] on steam hammer #{hid}.[/color]");
                return true;
            }

            case "valve":
            {
                uint hid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedRuneforgeHammerId;
                float open01 = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedOpen)
                    ? parsedOpen
                    : 0.85f;
                _pendingRuneforgeHammerRequests.Enqueue(new RuneforgeHammerCommandRequest(
                    RuneforgeHammerCommandKind.SetValve, hid, SVector3.Zero, RuneforgeHammerCycleMode.AutoForging, RuneforgeIngotAlloy.None, open01, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffbc75]Queued steam admission valve ({open01:P0}) on steam hammer #{hid}.[/color]");
                return true;
            }

            case "ingot":
            {
                uint hid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedRuneforgeHammerId;
                RuneforgeIngotAlloy alloy = parts.Length >= 4 ? ParseIngotAlloy(parts[3]) : RuneforgeIngotAlloy.RunicSteel;
                float tempK = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedTemp)
                    ? parsedTemp
                    : 1360.0f;
                _pendingRuneforgeHammerRequests.Enqueue(new RuneforgeHammerCommandRequest(
                    RuneforgeHammerCommandKind.LoadIngot, hid, SVector3.Zero, RuneforgeHammerCycleMode.AutoForging, alloy, tempK, 14.0f));
                _commandChat?.AddLogMessage($"[color=#ffbc75]Queued glowing {alloy} ingot ({tempK:F0}K) onto anvil die #{hid}.[/color]");
                return true;
            }

            case "quench":
            {
                uint hid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedRuneforgeHammerId;
                float waterKg = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedWater)
                    ? parsedWater
                    : 12.0f;
                _pendingRuneforgeHammerRequests.Enqueue(new RuneforgeHammerCommandRequest(
                    RuneforgeHammerCommandKind.Quench, hid, SVector3.Zero, RuneforgeHammerCycleMode.QuenchCycle, RuneforgeIngotAlloy.None, waterKg, 0.0f));
                _commandChat?.AddLogMessage($"[color=#8fd6ff]Queued anvil quench splash ({waterKg:F1}kg) & slag scale spall on hammer #{hid}.[/color]");
                return true;
            }

            case "boiler":
            {
                uint hid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedRuneforgeHammerId;
                float heatW = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedHeat)
                    ? parsedHeat
                    : 48000.0f;
                float addWaterKg = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedW)
                    ? parsedW
                    : 24.0f;
                _pendingRuneforgeHammerRequests.Enqueue(new RuneforgeHammerCommandRequest(
                    RuneforgeHammerCommandKind.StokeBoiler, hid, SVector3.Zero, RuneforgeHammerCycleMode.AutoForging, RuneforgeIngotAlloy.None, heatW, addWaterKg));
                _commandChat?.AddLogMessage($"[color=#ffbc75]Queued boiler-rune stoke ({heatW * 0.001f:F1}kW, +{addWaterKg:F1}kg water) on hammer #{hid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedRuneforgeHammerId;
                _inspectedRuneforgeHammerId = targetId;
                RuneforgeSteamHammerSnapshot snap = LatestRuneforgeSteamHammerSnapshot;
                if (TryFindRuneforgeHammerInSnapshot(snap, targetId, out RuneforgeHammerNode h))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#ffbc75]Runeforge Steam Hammer #{h.HammerId} [{h.OperationalState} | {h.CycleMode}] " +
                        $"Boiler={h.BoilerTempK:F0}K ({h.BoilerPressureKPa:F0}kPa) Water={h.BoilerWaterKg:F1}kg Valve={h.SteamValveOpen01:P0} | " +
                        $"Tup={h.TupMassKg:F0}kg Stroke={h.PistonStrokeMeters:F2}m LastBlow={h.LastImpactMomentumKgMps:F0}kg*m/s ({h.LastImpactEnergyJ * 0.001f:F1}kJ) | " +
                        $"Ingot={h.IngotAlloy} {h.IngotTempK:F0}K ({h.ForgingProgress01:P0}) SlagShed={h.TotalSlagScaleShedKg:F2}kg | AnvilSPL={h.AnvilSoundPressureLevelDb:F1}dB[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Runeforge steam hammer #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingRuneforgeHammerRequests.Enqueue(new RuneforgeHammerCommandRequest(
                    RuneforgeHammerCommandKind.Reset, 0u, SVector3.Zero, RuneforgeHammerCycleMode.Standby, RuneforgeIngotAlloy.None, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued runeforge steam hammers reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /steamhammer [status|spawn [tup_kg] [heat_w]|strike [id] [valve01]|cycle [id] [auto|single|quench|standby|damp]|valve [id] [open01]|ingot [id] [steel|bronze|mithril|stariron|adamant] [temp_k]|quench [id] [water_kg]|boiler [id] [heat_w] [water_kg]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindRuneforgeHammerInSnapshot(
        RuneforgeSteamHammerSnapshot snap,
        uint hammerId,
        out RuneforgeHammerNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.HammerCount, snap.Hammers.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Hammers[i].IsActive != 0 && snap.Hammers[i].HammerId == hammerId)
                {
                    found = snap.Hammers[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyRuneforgeHammerCommandLocked(RuneforgeHammerCommandRequest req)
    {
        if (_runeforgeHammerEngine == null) return;
        switch (req.Kind)
        {
            case RuneforgeHammerCommandKind.Spawn:
            {
                uint id = _runeforgeHammerEngine.RegisterHammer(
                    req.Position,
                    facingYawRad: 0.0f,
                    tupMassKg: req.FloatA,
                    boilerRuneHeatWatts: req.FloatB,
                    initialBoilerTempK: 475.0f,
                    initialBoilerWaterKg: 95.0f,
                    steamValveOpen01: 0.85f,
                    ingotAlloy: req.Alloy,
                    initialIngotTempK: 1340.0f,
                    cycleMode: req.CycleMode);
                if (id != 0u) _inspectedRuneforgeHammerId = id;
                break;
            }
            case RuneforgeHammerCommandKind.Strike:
                _runeforgeHammerEngine.StrikeSingleBlow(req.HammerId, req.FloatA);
                break;
            case RuneforgeHammerCommandKind.SetCycle:
                _runeforgeHammerEngine.SetCycleMode(req.HammerId, req.CycleMode);
                break;
            case RuneforgeHammerCommandKind.SetValve:
                _runeforgeHammerEngine.SetSteamValve(req.HammerId, req.FloatA);
                break;
            case RuneforgeHammerCommandKind.LoadIngot:
                _runeforgeHammerEngine.LoadIngot(req.HammerId, req.Alloy, req.FloatA, req.FloatB);
                break;
            case RuneforgeHammerCommandKind.Quench:
                _runeforgeHammerEngine.TriggerWaterQuench(req.HammerId, req.FloatA);
                break;
            case RuneforgeHammerCommandKind.StokeBoiler:
                _runeforgeHammerEngine.StokeBoilerRune(req.HammerId, req.FloatA, req.FloatB);
                break;
            case RuneforgeHammerCommandKind.Reset:
                _runeforgeHammerEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralRuneforgeHammerAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private static RuneforgeHammerCycleMode ParseHammerCycleMode(string token) => token.ToLowerInvariant() switch
    {
        "single" or "blow" or "strike" => RuneforgeHammerCycleMode.SingleBlow,
        "quench" => RuneforgeHammerCycleMode.QuenchCycle,
        "standby" or "idle" or "off" => RuneforgeHammerCycleMode.Standby,
        "damp" or "hold" or "mute" => RuneforgeHammerCycleMode.DampedHold,
        _ => RuneforgeHammerCycleMode.AutoForging
    };

    private static RuneforgeIngotAlloy ParseIngotAlloy(string token) => token.ToLowerInvariant() switch
    {
        "bronze" => RuneforgeIngotAlloy.DwarvenBronze,
        "mithril" => RuneforgeIngotAlloy.MithrilAlloy,
        "stariron" or "star" => RuneforgeIngotAlloy.StarIron,
        "adamant" or "adamantine" => RuneforgeIngotAlloy.AdamantFolded,
        "none" or "empty" => RuneforgeIngotAlloy.None,
        _ => RuneforgeIngotAlloy.RunicSteel
    };
}
