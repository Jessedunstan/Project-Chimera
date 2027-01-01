using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreKilnFrame = Chimera.Core.Physics.AetherKilnRetortSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="AetherKilnRetortEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, stamps physical
/// refractory clay-brick &amp; quartz hearth voxels into <see cref="VoxelWorld"/>, resolves
/// Hero physical collision and bellows treadle contact, renders strict CW-wound procedural
/// <see cref="ArrayMesh"/> clay-brick kiln domes, animated twin runic bellows, molten
/// quartz-glass retort crucibles, chimney updraft convection plumes, vitrified glaze slag
/// streams, and expanding thermal shock anneal wave rings using procedural bump-mapped
/// <see cref="ShaderMaterial"/>s (<c>cull_back</c>, <c>depth_draw_opaque</c>,
/// <c>CastShadow = On</c>), and handles <c>/kiln</c> and <c>/retort</c> Command Chat directives.
/// </summary>
public partial class MainWorld
{
    private enum AetherKilnCommandKind : byte
    {
        Spawn = 0,
        SetDiscipline = 1,
        SetBellowsRate = 2,
        PumpBellows = 3,
        StokeBurner = 4,
        LoadCharge = 5,
        TriggerSlagTap = 6,
        TriggerAnneal = 7,
        Reset = 8
    }

    private readonly record struct AetherKilnCommandRequest(
        AetherKilnCommandKind Kind,
        uint KilnId,
        SVector3 Position,
        AetherKilnDraftDiscipline Discipline,
        AetherKilnQuartzCharge Charge,
        float FloatA,
        float FloatB);

    private readonly object _aetherKilnLock = new();
    private AetherKilnRetortEngine? _aetherKilnEngine;
    private readonly AetherKilnRetortSnapshot _aetherKilnFallbackSnapshot = new();
    private readonly ConcurrentQueue<AetherKilnCommandRequest> _pendingAetherKilnRequests = new();
    private bool _aetherKilnInitialized;
    private uint _inspectedAetherKilnId = 1u;

    private Node3D? _aetherKilnRoot;
    private ArrayMesh? _kilnDomeMesh;
    private ArrayMesh? _kilnBellowsMesh;
    private ArrayMesh? _kilnCrucibleMesh;
    private ArrayMesh? _kilnEmberglowFlueMesh;
    private ArrayMesh? _kilnPlumeMesh;
    private ArrayMesh? _kilnSlagStreamMesh;
    private ArrayMesh? _kilnAnnealWaveMesh;
    private ArrayMesh? _kilnHeatShimmerShellMesh;
    private Shader? _kilnHeatWaveShader;

    private readonly ShaderMaterial?[] _kilnDomeMaterials = new ShaderMaterial?[AetherKilnRetortEngine.MaxKilns];
    private readonly ShaderMaterial?[] _kilnBellowsMaterials = new ShaderMaterial?[AetherKilnRetortEngine.MaxKilns];
    private readonly ShaderMaterial?[] _kilnCrucibleMaterials = new ShaderMaterial?[AetherKilnRetortEngine.MaxKilns];
    private readonly ShaderMaterial?[] _kilnFlueMaterials = new ShaderMaterial?[AetherKilnRetortEngine.MaxKilns];
    private readonly ShaderMaterial?[] _kilnHeatWaveMaterials = new ShaderMaterial?[AetherKilnRetortEngine.MaxKilns];
    private readonly ShaderMaterial?[] _kilnPlumeMaterials = new ShaderMaterial?[AetherKilnRetortEngine.MaxConvectionPlumes];
    private readonly ShaderMaterial?[] _kilnSlagMaterials = new ShaderMaterial?[AetherKilnRetortEngine.MaxSlagStreams];
    private readonly ShaderMaterial?[] _kilnAnnealWaveMaterials = new ShaderMaterial?[AetherKilnRetortEngine.MaxAnnealWaves];

    private readonly Node3D?[] _kilnNodeRoots = new Node3D?[AetherKilnRetortEngine.MaxKilns];
    private readonly MeshInstance3D?[] _kilnDomeMeshes = new MeshInstance3D?[AetherKilnRetortEngine.MaxKilns];
    private readonly MeshInstance3D?[] _kilnLeftBellowsMeshes = new MeshInstance3D?[AetherKilnRetortEngine.MaxKilns];
    private readonly MeshInstance3D?[] _kilnRightBellowsMeshes = new MeshInstance3D?[AetherKilnRetortEngine.MaxKilns];
    private readonly MeshInstance3D?[] _kilnCrucibleMeshes = new MeshInstance3D?[AetherKilnRetortEngine.MaxKilns];
    private readonly MeshInstance3D?[] _kilnFlueMeshes = new MeshInstance3D?[AetherKilnRetortEngine.MaxKilns];
    private readonly MeshInstance3D?[] _kilnHeatWaveMeshes = new MeshInstance3D?[AetherKilnRetortEngine.MaxKilns];
    private readonly OmniLight3D?[] _kilnLights = new OmniLight3D?[AetherKilnRetortEngine.MaxKilns];
    private readonly Label3D?[] _kilnLabels = new Label3D?[AetherKilnRetortEngine.MaxKilns];

    private readonly MeshInstance3D?[] _kilnPlumeMeshes = new MeshInstance3D?[AetherKilnRetortEngine.MaxConvectionPlumes];
    private readonly MeshInstance3D?[] _kilnSlagMeshes = new MeshInstance3D?[AetherKilnRetortEngine.MaxSlagStreams];
    private readonly MeshInstance3D?[] _kilnAnnealWaveMeshes = new MeshInstance3D?[AetherKilnRetortEngine.MaxAnnealWaves];

    private ulong _lastKilnLabelRefreshTick = ulong.MaxValue;
    private uint _lastKilnInspectedRenderId = uint.MaxValue;

    private const float KilnLabelDistSq = 32.0f * 32.0f;
    private const float KilnNearDistSq = 48.0f * 48.0f;
    private const float KilnFarDistSq = 96.0f * 96.0f;

    private struct AetherKilnLabelKey : IEquatable<AetherKilnLabelKey>
    {
        public uint KilnId;
        public int State;
        public int Discipline;
        public bool Inspected;
        public bool Anchored;
        public int DomeTempK;
        public int DomeTempC;
        public int LiningPct;
        public int DraftX100;
        public int UpdraftX10;
        public int QuartzCharge;
        public int CrucibleTempK;
        public int MeltPct;
        public int Visc;
        public int YieldX100;
        public int SlagPoolX100;
        public int SlagTappedX100;
        public uint AnnealWaves;
        public int AnnealRelPct;

        public readonly bool Equals(AetherKilnLabelKey o) =>
            KilnId == o.KilnId && State == o.State && Discipline == o.Discipline &&
            Inspected == o.Inspected && Anchored == o.Anchored &&
            DomeTempK == o.DomeTempK && DomeTempC == o.DomeTempC && LiningPct == o.LiningPct &&
            DraftX100 == o.DraftX100 && UpdraftX10 == o.UpdraftX10 &&
            QuartzCharge == o.QuartzCharge && CrucibleTempK == o.CrucibleTempK &&
            MeltPct == o.MeltPct && Visc == o.Visc && YieldX100 == o.YieldX100 &&
            SlagPoolX100 == o.SlagPoolX100 && SlagTappedX100 == o.SlagTappedX100 &&
            AnnealWaves == o.AnnealWaves && AnnealRelPct == o.AnnealRelPct;
    }

    private struct AetherKilnRenderCache
    {
        public bool HasRendered;
        public byte LastLodTier;
        public GVector3 RootPos;
        public float RootYaw;
        public bool BellowsPosSet;
        public float LeftCompress;
        public float RightCompress;
        public float CrucibleY;
        public bool HeatTintSet;
        public bool LabelPosSet;
        public bool HasLabelKey;
        public AetherKilnLabelKey LabelKey;
    }

    private struct AetherKilnPlumeRenderCache
    {
        public bool HasRendered;
        public GVector3 Origin;
        public GVector3 Scale;
        public float IsAnneal;
    }

    private struct AetherKilnSlagRenderCache
    {
        public bool HasRendered;
        public GVector3 Pos;
        public GVector3 Rot;
        public GVector3 Scale;
    }

    private struct AetherKilnWaveRenderCache
    {
        public bool HasRendered;
        public GVector3 Origin;
        public GVector3 Scale;
        public float Yaw;
    }

    private readonly AetherKilnRenderCache[] _kilnRenderCaches = new AetherKilnRenderCache[AetherKilnRetortEngine.MaxKilns];
    private readonly AetherKilnPlumeRenderCache[] _kilnPlumeCaches = new AetherKilnPlumeRenderCache[AetherKilnRetortEngine.MaxConvectionPlumes];
    private readonly AetherKilnSlagRenderCache[] _kilnSlagCaches = new AetherKilnSlagRenderCache[AetherKilnRetortEngine.MaxSlagStreams];
    private readonly AetherKilnWaveRenderCache[] _kilnWaveCaches = new AetherKilnWaveRenderCache[AetherKilnRetortEngine.MaxAnnealWaves];

    private static bool KilnVecNear(in GVector3 a, in GVector3 b, float eps = 1e-4f) =>
        MathF.Abs(a.X - b.X) <= eps && MathF.Abs(a.Y - b.Y) <= eps && MathF.Abs(a.Z - b.Z) <= eps;

    public DoubleBufferedSnapshot<AetherKilnRetortSnapshot>? AetherKilnRetortSnapshotBuffer =>
        _aetherKilnEngine?.SnapshotBuffer;

    public AetherKilnRetortSnapshot LatestAetherKilnRetortSnapshot =>
        _aetherKilnEngine?.SnapshotBuffer.Current ?? _aetherKilnFallbackSnapshot;

    public void InitAetherKilnRetorts()
    {
        SVector3 anchorPrime = ResolveProceduralAetherKilnAnchor(
            _shelterCenterPos.X + 10.5f,
            _shelterCenterPos.Z + 7.5f);
        SVector3 anchorObsidian = ResolveProceduralAetherKilnAnchor(
            _shelterCenterPos.X + 15.0f,
            _shelterCenterPos.Z + 4.0f);

        SeedAetherKilnRetortVoxels(anchorPrime);
        SeedAetherKilnRetortVoxels(anchorObsidian);

        lock (_aetherKilnLock)
        {
            _aetherKilnEngine ??= new AetherKilnRetortEngine();
            _aetherKilnEngine.Reset();
            _aetherKilnEngine.AttachFluxBus(_causalFluxBus);
            _aetherKilnEngine.AttachUnifiedField(_unifiedPotentialField);
            _aetherKilnEngine.AttachDfThermodynamics(
                _workOrderDfThermo,
                new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            uint idPrime = _aetherKilnEngine.RegisterKiln(
                anchorPrime,
                facingYawRad: -0.35f,
                quartzCharge: AetherKilnQuartzCharge.AetherQuartz,
                crucibleChargeMassKg: 32.0f,
                baseBurnerHeatWatts: 46000.0f,
                initialDomeTempK: 1520.0f,
                initialCrucibleTempK: 1490.0f,
                bellowsCycleHz: 0.90f,
                chimneyHeightMeters: 4.50f,
                draftDiscipline: AetherKilnDraftDiscipline.TwinBellowsSteady);

            _aetherKilnEngine.RegisterKiln(
                anchorObsidian,
                facingYawRad: 0.55f,
                quartzCharge: AetherKilnQuartzCharge.ObsidianFrit,
                crucibleChargeMassKg: 26.0f,
                baseBurnerHeatWatts: 54000.0f,
                initialDomeTempK: 1440.0f,
                initialCrucibleTempK: 1380.0f,
                bellowsCycleHz: 1.15f,
                chimneyHeightMeters: 4.10f,
                draftDiscipline: AetherKilnDraftDiscipline.AnnealQuenchCycle);

            if (idPrime != 0u) _inspectedAetherKilnId = idPrime;

            _aetherKilnEngine.Step(
                0UL,
                _voxelWorld,
                _workOrderDfThermo,
                _causalFluxBus,
                _unifiedPotentialField);
            _aetherKilnInitialized = true;
        }
    }

    public void StepAetherKilnRetorts(ulong microTick)
    {
        if (!_aetherKilnInitialized)
        {
            InitAetherKilnRetorts();
        }

        lock (_aetherKilnLock)
        {
            if (_aetherKilnEngine == null) return;

            _aetherKilnEngine.AttachFluxBus(_causalFluxBus);
            _aetherKilnEngine.AttachUnifiedField(_unifiedPotentialField);
            _aetherKilnEngine.AttachDfThermodynamics(
                _workOrderDfThermo,
                new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            while (_pendingAetherKilnRequests.TryDequeue(out AetherKilnCommandRequest req))
            {
                ApplyAetherKilnCommandLocked(req);
            }

            if (_cameraController != null && _voxelWorld != null && !_isPaused)
            {
                lock (_heroInputLock)
                {
                    bool grounded = _heroKinematicBody.IsGrounded;
                    if (_aetherKilnEngine.ResolveHeroCollision(
                            ref _heroKinematicBody.Position,
                            ref _heroKinematicBody.Velocity,
                            ref grounded,
                            _heroKinematicBody.HalfExtents.X,
                            _heroKinematicBody.HalfExtents.Y * 2.0f))
                    {
                        if (grounded)
                        {
                            _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
                        }
                    }

                    bool pumpContact = _heroKinematicBody.Velocity.LengthSquared() > 0.25f;
                    _aetherKilnEngine.StepHeroProximityInteraction(_heroKinematicBody.Position, pumpContact, microTick);
                }
            }

            _aetherKilnEngine.Step(
                microTick,
                _voxelWorld,
                _workOrderDfThermo,
                _causalFluxBus,
                _unifiedPotentialField);

            // Deposit cooled vitrified glaze slag voxels into the catch basin when tapping
            if (_voxelWorld != null && (microTick % 60UL) == 0UL)
            {
                ReadOnlySpan<AetherKilnRetortNode> kilns = _aetherKilnEngine.Kilns;
                for (int i = 0; i < kilns.Length; i++)
                {
                    ref readonly AetherKilnRetortNode k = ref kilns[i];
                    if (k.IsActive != 0 && k.IsSlagTapping != 0 && k.SlagFlowKgPerSec > 0.15f)
                    {
                        int sx = (int)MathF.Floor(k.Position.X + 1.0f);
                        int sy = (int)MathF.Floor(k.Position.Y);
                        int sz = (int)MathF.Floor(k.Position.Z);
                        if (_voxelWorld.GetVoxel(sx, sy, sz).IsAir)
                        {
                            ushort slagTemp = (ushort)Math.Clamp((int)MathF.Round(k.CrucibleTempK * 0.72f), 420, 1400);
                            _voxelWorld.SetVoxel(sx, sy, sz, CoreVoxel.CreateArchitectural(MaterialId.MineralSlag, slagTemp, bioluminescence: 45));
                            RequestRemesh(RemeshWriter.Construction);
                        }
                    }
                }
            }
        }
    }

    public void RenderAetherKilnRetorts()
    {
        AetherKilnRetortSnapshot snap = LatestAetherKilnRetortSnapshot;
        if (!snap.Initialized) return;

        EnsureAetherKilnVisualRoot();
        if (_aetherKilnRoot == null ||
            _kilnDomeMesh == null ||
            _kilnBellowsMesh == null ||
            _kilnCrucibleMesh == null ||
            _kilnEmberglowFlueMesh == null ||
            _kilnPlumeMesh == null ||
            _kilnSlagStreamMesh == null ||
            _kilnAnnealWaveMesh == null)
        {
            return;
        }

        bool wantRootVisible = !_isPaused && snap.KilnCount > 0;
        if (_aetherKilnRoot.Visible != wantRootVisible)
        {
            _aetherKilnRoot.Visible = wantRootVisible;
        }
        if (!wantRootVisible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * AetherKilnRetortEngine.FixedDeltaTime;
        bool refreshLabels = _lastKilnLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastKilnLabelRefreshTick >= 15UL ||
                             _lastKilnInspectedRenderId != _inspectedAetherKilnId;
        if (refreshLabels)
        {
            _lastKilnLabelRefreshTick = tick;
            _lastKilnInspectedRenderId = _inspectedAetherKilnId;
        }

        GVector3 camPos = (_cameraController?.Camera is { } cam && GodotObject.IsInstanceValid(cam) && cam.IsInsideTree())
            ? cam.GlobalPosition
            : (_cameraController?.HeroPosition ?? GVector3.Zero);

        for (int i = 0; i < AetherKilnRetortEngine.MaxKilns; i++)
        {
            bool active = i < snap.KilnCount && snap.Kilns[i].IsActive != 0;
            if (!active)
            {
                if (_kilnNodeRoots[i] != null && _kilnNodeRoots[i]!.Visible)
                {
                    _kilnNodeRoots[i]!.Visible = false;
                }
                _kilnRenderCaches[i].HasRendered = false;
                _kilnRenderCaches[i].HasLabelKey = false;
                continue;
            }

            ref readonly AetherKilnRetortNode kiln = ref snap.Kilns[i];
            ref AetherKilnRenderCache cache = ref _kilnRenderCaches[i];

            GVector3 worldPos = new GVector3(kiln.Position.X, kiln.Position.Y, kiln.Position.Z);
            float distSq = worldPos.DistanceSquaredTo(camPos);
            byte lodTier = distSq <= KilnNearDistSq ? (byte)0 : (distSq <= KilnFarDistSq ? (byte)1 : (byte)2);

            bool shouldUpdateVisuals = !cache.HasRendered ||
                                       lodTier != cache.LastLodTier ||
                                       lodTier == 0 ||
                                       (lodTier == 1 && ((tick + (ulong)i) & 7UL) == 0UL) ||
                                       (lodTier == 2 && ((tick + (ulong)i) % 12UL) == 0UL);
            if (!shouldUpdateVisuals)
            {
                continue;
            }

            EnsureAetherKilnVisual(i);

            Node3D root = _kilnNodeRoots[i]!;
            MeshInstance3D leftBellows = _kilnLeftBellowsMeshes[i]!;
            MeshInstance3D rightBellows = _kilnRightBellowsMeshes[i]!;
            MeshInstance3D crucibleMesh = _kilnCrucibleMeshes[i]!;
            MeshInstance3D? heatMesh = _kilnHeatWaveMeshes[i];
            OmniLight3D light = _kilnLights[i]!;
            ShaderMaterial domeMat = _kilnDomeMaterials[i]!;
            ShaderMaterial bellowsMat = _kilnBellowsMaterials[i]!;
            ShaderMaterial crucibleMat = _kilnCrucibleMaterials[i]!;
            ShaderMaterial flueMat = _kilnFlueMaterials[i]!;
            ShaderMaterial? heatMat = _kilnHeatWaveMaterials[i];
            Label3D label = _kilnLabels[i]!;

            if (!root.Visible) root.Visible = true;
            if (!cache.HasRendered || !KilnVecNear(cache.RootPos, worldPos))
            {
                root.GlobalPosition = worldPos;
                cache.RootPos = worldPos;
            }
            if (!cache.HasRendered || MathF.Abs(cache.RootYaw - kiln.FacingYawRad) > 1e-4f)
            {
                root.Rotation = new GVector3(0.0f, kiln.FacingYawRad, 0.0f);
                cache.RootYaw = kiln.FacingYawRad;
            }

            float domeGlow01 = Math.Clamp(kiln.DomeGlow01, 0.0f, 1.0f);
            float crucibleGlow01 = Math.Clamp(kiln.CrucibleGlow01, 0.0f, 1.0f);
            float ember01 = Math.Clamp(kiln.EmberglowIntensity01, 0.0f, 1.0f);

            // Twin runic bellows wings hinge & compress 180-deg out of phase
            float leftCompress = Math.Clamp(kiln.LeftBellowsCompression01, 0.0f, 1.0f);
            float rightCompress = Math.Clamp(kiln.RightBellowsCompression01, 0.0f, 1.0f);
            if (!cache.BellowsPosSet)
            {
                leftBellows.Position = new GVector3(-1.05f, 0.56f, -0.26f);
                rightBellows.Position = new GVector3(-1.05f, 0.56f, 0.26f);
                cache.BellowsPosSet = true;
            }
            if (!cache.HasRendered || MathF.Abs(cache.LeftCompress - leftCompress) > 1e-4f)
            {
                leftBellows.Rotation = new GVector3(0.0f, 0.0f, (leftCompress - 0.5f) * 0.44f);
                leftBellows.Scale = new GVector3(1.0f, 0.72f + (0.48f * (1.0f - leftCompress)), 1.0f);
                cache.LeftCompress = leftCompress;
            }
            if (!cache.HasRendered || MathF.Abs(cache.RightCompress - rightCompress) > 1e-4f)
            {
                rightBellows.Rotation = new GVector3(0.0f, 0.0f, (rightCompress - 0.5f) * 0.44f);
                rightBellows.Scale = new GVector3(1.0f, 0.72f + (0.48f * (1.0f - rightCompress)), 1.0f);
                cache.RightCompress = rightCompress;
            }

            // Crucible rises gently with retort vapor pressure when molten
            bool hasCharge = kiln.QuartzCharge != AetherKilnQuartzCharge.Empty && kiln.CrucibleChargeMassKg > 0.05f;
            if (crucibleMesh.Visible != hasCharge) crucibleMesh.Visible = hasCharge;
            if (hasCharge)
            {
                float vaporBob = kiln.IsCrucibleMolten
                    ? 0.015f * MathF.Sin(simTimeSec * 6.5f + kiln.KilnId)
                    : 0.0f;
                float crucibleY = 1.12f + vaporBob;
                if (!cache.HasRendered || MathF.Abs(cache.CrucibleY - crucibleY) > 1e-4f)
                {
                    crucibleMesh.Position = new GVector3(0.0f, crucibleY, 0.0f);
                    cache.CrucibleY = crucibleY;
                }
                crucibleMat.SetShaderParameter(ApparatusUniforms.Get("u_crucible_glow01"), crucibleGlow01);
                crucibleMat.SetShaderParameter(ApparatusUniforms.Get("u_melt_frac01"), kiln.CrucibleMeltFraction01);
                crucibleMat.SetShaderParameter(ApparatusUniforms.Get("u_anneal01"), kiln.AnnealWaveIntensity01);
                crucibleMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (kiln.KilnId * 0.4f));
            }

            domeMat.SetShaderParameter(ApparatusUniforms.Get("u_dome_glow01"), domeGlow01);
            domeMat.SetShaderParameter(ApparatusUniforms.Get("u_thermal_stress01"), kiln.DomeThermalStress01);
            domeMat.SetShaderParameter(ApparatusUniforms.Get("u_lining_integrity01"), kiln.RefractoryLiningIntegrity01);
            domeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (kiln.KilnId * 0.3f));

            bellowsMat.SetShaderParameter(ApparatusUniforms.Get("u_airflow01"), Math.Clamp(kiln.DraftAirflowKgPerSec / 1.4f, 0.0f, 1.0f));
            bellowsMat.SetShaderParameter(ApparatusUniforms.Get("u_hero_pump01"), kiln.HeroPumpBoost01);
            bellowsMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (kiln.KilnId * 0.5f));

            flueMat.SetShaderParameter(ApparatusUniforms.Get("u_ember01"), ember01);
            flueMat.SetShaderParameter(ApparatusUniforms.Get("u_slag_tap01"), kiln.SlagTapValveOpen01);
            flueMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (kiln.KilnId * 0.25f));

            float lightIntensity = lodTier < 2 ? MathF.Max(ember01, crucibleGlow01) : 0.0f;
            bool wantLight = lightIntensity > 0.04f;
            if (light.Visible != wantLight) light.Visible = wantLight;
            if (wantLight)
            {
                float flicker = 0.91f + (0.09f * MathF.Sin((simTimeSec * 11.5f) + kiln.KilnId));
                GColor emberOrange = new GColor(1.00f, 0.32f, 0.07f);
                GColor quartzWhite = new GColor(1.00f, 0.88f, 0.56f);
                light.LightColor = emberOrange.Lerp(quartzWhite, crucibleGlow01);
                light.LightEnergy = (0.55f + (2.75f * lightIntensity) + (0.85f * kiln.AnnealWaveIntensity01)) * flicker;
            }

            if (heatMesh != null && heatMat != null)
            {
                float heatActivity = lodTier < 2 ? MathF.Max(domeGlow01 * 0.8f, MathF.Max(crucibleGlow01, kiln.AnnealWaveIntensity01)) : 0.0f;
                bool wantHeat = heatActivity > 0.14f;
                if (heatMesh.Visible != wantHeat) heatMesh.Visible = wantHeat;
                if (wantHeat)
                {
                    heatMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (kiln.KilnId * 0.65f));
                    heatMat.SetShaderParameter(ApparatusUniforms.Get("u_heat_intensity"), Math.Clamp(heatActivity * 1.4f, 0.25f, 2.2f));
                    if (!cache.HeatTintSet)
                    {
                        heatMat.SetShaderParameter(ApparatusUniforms.Get("u_tint_warm"), new GColor(1.00f, 0.56f, 0.20f, 1.0f));
                        cache.HeatTintSet = true;
                    }
                }
            }

            bool nearForLabel = distSq <= KilnLabelDistSq;
            if (label.Visible != nearForLabel)
            {
                label.Visible = nearForLabel;
            }
            if (nearForLabel && (refreshLabels || !cache.HasLabelKey))
            {
                if (!cache.LabelPosSet)
                {
                    label.Position = new GVector3(0.0f, 4.45f, 0.0f);
                    cache.LabelPosSet = true;
                }
                AetherKilnLabelKey nextKey = new()
                {
                    KilnId = kiln.KilnId,
                    State = (int)kiln.OperationalState,
                    Discipline = (int)kiln.DraftDiscipline,
                    Inspected = kiln.KilnId == _inspectedAetherKilnId,
                    Anchored = kiln.IsAnchoredInBrickOrStone != 0,
                    DomeTempK = (int)MathF.Round(kiln.DomeTempK),
                    DomeTempC = (int)MathF.Round(kiln.DomeTempC),
                    LiningPct = (int)MathF.Round(kiln.RefractoryLiningIntegrity01 * 100.0f),
                    DraftX100 = (int)MathF.Round(kiln.DraftAirflowKgPerSec * 100.0f),
                    UpdraftX10 = (int)MathF.Round(kiln.ChimneyDraftVelocityMps * 10.0f),
                    QuartzCharge = (int)kiln.QuartzCharge,
                    CrucibleTempK = (int)MathF.Round(kiln.CrucibleTempK),
                    MeltPct = (int)MathF.Round(kiln.CrucibleMeltFraction01 * 100.0f),
                    Visc = (int)MathF.Round(kiln.CrucibleViscosityPaS),
                    YieldX100 = (int)MathF.Round(kiln.RetortDistillateYieldKg * 100.0f),
                    SlagPoolX100 = (int)MathF.Round(kiln.SlagPoolMassKg * 100.0f),
                    SlagTappedX100 = (int)MathF.Round(kiln.TotalSlagTappedKg * 100.0f),
                    AnnealWaves = kiln.AnnealWaveCount,
                    AnnealRelPct = (int)MathF.Round(kiln.AnnealStressRelief01 * 100.0f)
                };
                if (!cache.HasLabelKey || !cache.LabelKey.Equals(nextKey))
                {
                    cache.LabelKey = nextKey;
                    cache.HasLabelKey = true;
                    string inspectTag = nextKey.Inspected ? " [INSPECTED]" : string.Empty;
                    string anchorTag = nextKey.Anchored ? "REFRACTORY-BED" : "UNSEATED";
                    label.Text =
                        $"AETHER KILN RETORT #{kiln.KilnId} [{kiln.OperationalState} | {kiln.DraftDiscipline}]{inspectTag}\n" +
                        $"Dome={kiln.DomeTempK:F0}K ({kiln.DomeTempC:F0}C) Lining={kiln.RefractoryLiningIntegrity01:P0} | Draft={kiln.DraftAirflowKgPerSec:F2}kg/s Updraft={kiln.ChimneyDraftVelocityMps:F1}m/s | {anchorTag}\n" +
                        $"Crucible={kiln.QuartzCharge} {kiln.CrucibleTempK:F0}K (Melt={kiln.CrucibleMeltFraction01:P0}, Visc={kiln.CrucibleViscosityPaS:F0}Pa*s) | Yield={kiln.RetortDistillateYieldKg:F2}kg\n" +
                        $"SlagPool={kiln.SlagPoolMassKg:F2}kg Tapped={kiln.TotalSlagTappedKg:F2}kg | AnnealWaves={kiln.AnnealWaveCount} (Rel={kiln.AnnealStressRelief01:P0})";
                }
            }

            cache.HasRendered = true;
            cache.LastLodTier = lodTier;
        }

        // Rising chimney updraft convection plumes
        for (int p = 0; p < AetherKilnRetortEngine.MaxConvectionPlumes; p++)
        {
            bool activePlume = p < snap.PlumeCount && snap.Plumes[p].IsActive != 0;
            if (!activePlume)
            {
                if (_kilnPlumeMeshes[p] != null && _kilnPlumeMeshes[p]!.Visible)
                {
                    _kilnPlumeMeshes[p]!.Visible = false;
                }
                _kilnPlumeCaches[p].HasRendered = false;
                continue;
            }

            ref readonly AetherKilnConvectionPlumeNode plume = ref snap.Plumes[p];
            GVector3 origin = new GVector3(plume.Origin.X, plume.Origin.Y, plume.Origin.Z);
            float distSq = origin.DistanceSquaredTo(camPos);
            if (distSq > KilnFarDistSq)
            {
                if (_kilnPlumeMeshes[p] != null && _kilnPlumeMeshes[p]!.Visible)
                {
                    _kilnPlumeMeshes[p]!.Visible = false;
                }
                _kilnPlumeCaches[p].HasRendered = false;
                continue;
            }

            ref AetherKilnPlumeRenderCache pCache = ref _kilnPlumeCaches[p];
            if (distSq > KilnNearDistSq && pCache.HasRendered && ((tick + (ulong)p) & 7UL) != 0UL)
            {
                continue;
            }

            EnsureAetherKilnPlumeVisual(p);

            MeshInstance3D plumeMesh = _kilnPlumeMeshes[p]!;
            ShaderMaterial plumeMat = _kilnPlumeMaterials[p]!;
            if (!plumeMesh.Visible) plumeMesh.Visible = true;

            float height = MathF.Max(0.45f, plume.Apex.Y - plume.Origin.Y);
            float radius = MathF.Max(0.24f, plume.RadiusMeters);
            GVector3 scale = new GVector3(radius, height, radius);

            if (!pCache.HasRendered || !KilnVecNear(pCache.Origin, origin))
            {
                plumeMesh.GlobalPosition = origin;
                pCache.Origin = origin;
            }
            if (!pCache.HasRendered || !KilnVecNear(pCache.Scale, scale))
            {
                plumeMesh.Scale = scale;
                pCache.Scale = scale;
            }

            float isAnneal = plume.IsAnnealSteamBurst != 0 ? 1.0f : 0.0f;
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_ember01"), plume.EmberDensity01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), plume.HeatIntensity01);
            if (!pCache.HasRendered || MathF.Abs(pCache.IsAnneal - isAnneal) > 1e-4f)
            {
                plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_is_anneal"), isAnneal);
                pCache.IsAnneal = isAnneal;
            }
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (p * 0.45f));
            pCache.HasRendered = true;
        }

        // Vitrified glaze slag tapping streams & beads
        for (int s = 0; s < AetherKilnRetortEngine.MaxSlagStreams; s++)
        {
            bool activeSlag = s < snap.SlagStreamCount && snap.SlagStreams[s].IsActive != 0;
            if (!activeSlag)
            {
                if (_kilnSlagMeshes[s] != null && _kilnSlagMeshes[s]!.Visible)
                {
                    _kilnSlagMeshes[s]!.Visible = false;
                }
                _kilnSlagCaches[s].HasRendered = false;
                continue;
            }

            ref readonly AetherKilnSlagStreamNode slag = ref snap.SlagStreams[s];
            GVector3 pos = new GVector3(slag.Position.X, slag.Position.Y, slag.Position.Z);
            float distSq = pos.DistanceSquaredTo(camPos);
            if (distSq > KilnFarDistSq)
            {
                if (_kilnSlagMeshes[s] != null && _kilnSlagMeshes[s]!.Visible)
                {
                    _kilnSlagMeshes[s]!.Visible = false;
                }
                _kilnSlagCaches[s].HasRendered = false;
                continue;
            }

            ref AetherKilnSlagRenderCache sCache = ref _kilnSlagCaches[s];
            if (distSq > KilnNearDistSq && sCache.HasRendered && ((tick + (ulong)s) & 7UL) != 0UL)
            {
                continue;
            }

            EnsureAetherKilnSlagVisual(s);

            MeshInstance3D slagMesh = _kilnSlagMeshes[s]!;
            ShaderMaterial slagMat = _kilnSlagMaterials[s]!;
            if (!slagMesh.Visible) slagMesh.Visible = true;

            GVector3 rot = new GVector3(slag.AgeSec * 2.4f + s, slag.AgeSec * 3.1f, s * 0.6f);
            float beadScale = 0.09f + Math.Clamp(slag.MassKg * 0.14f, 0.0f, 0.12f);
            GVector3 scale = slag.IsSolidifiedBead != 0
                ? new GVector3(beadScale * 1.35f, beadScale * 0.55f, beadScale * 1.35f)
                : new GVector3(beadScale, beadScale * 1.55f, beadScale);

            if (!sCache.HasRendered || !KilnVecNear(sCache.Pos, pos))
            {
                slagMesh.GlobalPosition = pos;
                sCache.Pos = pos;
            }
            if (!sCache.HasRendered || !KilnVecNear(sCache.Rot, rot))
            {
                slagMesh.Rotation = rot;
                sCache.Rot = rot;
            }
            if (!sCache.HasRendered || !KilnVecNear(sCache.Scale, scale))
            {
                slagMesh.Scale = scale;
                sCache.Scale = scale;
            }

            float slagGlow01 = Math.Clamp((slag.TempK - 720.0f) / 760.0f, 0.0f, 1.0f);
            slagMat.SetShaderParameter(ApparatusUniforms.Get("u_slag_heat01"), slagGlow01);
            slagMat.SetShaderParameter(ApparatusUniforms.Get("u_vitrified01"), slag.Vitrification01);
            sCache.HasRendered = true;
        }

        // Expanding thermal shock anneal wave rings
        for (int w = 0; w < AetherKilnRetortEngine.MaxAnnealWaves; w++)
        {
            bool activeWave = w < snap.AnnealWaveCount && snap.AnnealWaves[w].IsActive != 0;
            if (!activeWave)
            {
                if (_kilnAnnealWaveMeshes[w] != null && _kilnAnnealWaveMeshes[w]!.Visible)
                {
                    _kilnAnnealWaveMeshes[w]!.Visible = false;
                }
                _kilnWaveCaches[w].HasRendered = false;
                continue;
            }

            ref readonly AetherKilnAnnealWaveNode wave = ref snap.AnnealWaves[w];
            GVector3 origin = new GVector3(wave.Origin.X, wave.Origin.Y, wave.Origin.Z);
            float distSq = origin.DistanceSquaredTo(camPos);
            float maxVisDist = 96.0f + wave.RadiusMeters;
            if (distSq > maxVisDist * maxVisDist)
            {
                if (_kilnAnnealWaveMeshes[w] != null && _kilnAnnealWaveMeshes[w]!.Visible)
                {
                    _kilnAnnealWaveMeshes[w]!.Visible = false;
                }
                _kilnWaveCaches[w].HasRendered = false;
                continue;
            }

            ref AetherKilnWaveRenderCache wCache = ref _kilnWaveCaches[w];
            float nearWaveDist = 48.0f + wave.RadiusMeters;
            if (distSq > nearWaveDist * nearWaveDist && wCache.HasRendered && ((tick + (ulong)w) & 7UL) != 0UL)
            {
                continue;
            }

            EnsureAetherKilnAnnealWaveVisual(w);

            MeshInstance3D waveMesh = _kilnAnnealWaveMeshes[w]!;
            ShaderMaterial waveMat = _kilnAnnealWaveMaterials[w]!;
            if (!waveMesh.Visible) waveMesh.Visible = true;

            float r = MathF.Max(0.4f, wave.RadiusMeters);
            GVector3 scale = new GVector3(r, 1.0f + (0.4f * wave.Amplitude01), r);
            float yaw = simTimeSec * 1.8f + w;

            if (!wCache.HasRendered || !KilnVecNear(wCache.Origin, origin))
            {
                waveMesh.GlobalPosition = origin;
                wCache.Origin = origin;
            }
            if (!wCache.HasRendered || !KilnVecNear(wCache.Scale, scale))
            {
                waveMesh.Scale = scale;
                wCache.Scale = scale;
            }
            if (!wCache.HasRendered || MathF.Abs(wCache.Yaw - yaw) > 1e-4f)
            {
                waveMesh.Rotation = new GVector3(0.0f, yaw, 0.0f);
                wCache.Yaw = yaw;
            }

            waveMat.SetShaderParameter(ApparatusUniforms.Get("u_amp01"), wave.Amplitude01);
            waveMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (w * 0.3f));
            wCache.HasRendered = true;
        }
    }

    public string BuildAetherKilnRetortsDebugLine()
    {
        AetherKilnRetortSnapshot snap = LatestAetherKilnRetortSnapshot;
        if (!snap.Initialized) return "Aether Kiln Retorts: Dormant";
        CoreKilnFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Aether Kiln Retorts: {f.ActiveKilnCount} (Molten:{f.MoltenCrucibleCount} Tapping:{f.SlagTappingCount} Waves:{f.AnnealWaveActiveCount} Plumes:{f.ActivePlumeCount}) | " +
            $"DomeMean={f.MeanDomeTempK:F0}K PeakCrucible={f.PeakCrucibleTempK:F0}K Draft={f.MeanChimneyDraftMps:F1}m/s | " +
            $"Batches={f.TotalBatchesCompleted} Yield={f.TotalDistillateYieldKg:F2}kg Slag={f.TotalSlagTappedKg:F2}kg Anneal={f.TotalAnnealWaves} [/kiln|/retort]");
    }

    public bool HandleAetherKilnRetortCommand(string[] args)
    {
        if (args == null || args.Length == 0) return false;

        string verb = args[0].ToLowerInvariant();
        if (verb != "/kiln" && verb != "kiln" && verb != "/retort" && verb != "retort")
        {
            return false;
        }

        if (!_aetherKilnInitialized)
        {
            InitAetherKilnRetorts();
        }

        string sub = args.Length > 1 ? args[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#ff9e66]{BuildAetherKilnRetortsDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralAetherKilnAnchor(_cameraController.HeroPosition.X + 3.5f, _cameraController.HeroPosition.Z + 3.5f)
                    : ResolveProceduralAetherKilnAnchor(_shelterCenterPos.X + 10.5f, _shelterCenterPos.Z + 7.5f);
                AetherKilnQuartzCharge charge = args.Length >= 3 ? ParseQuartzCharge(args[2]) : AetherKilnQuartzCharge.AetherQuartz;
                float heatW = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedHeat)
                    ? parsedHeat
                    : AetherKilnRetortEngine.DefaultBaseBurnerHeatWatts;
                _pendingAetherKilnRequests.Enqueue(new AetherKilnCommandRequest(
                    AetherKilnCommandKind.Spawn, 0u, p, AetherKilnDraftDiscipline.TwinBellowsSteady, charge, heatW, AetherKilnRetortEngine.DefaultCrucibleChargeKg));
                _commandChat?.AddLogMessage($"[color=#ff9e66]Queued Aether Kiln Retort masonry erection ({charge}, Heat={heatW * 0.001f:F1}kW).[/color]");
                return true;
            }

            case "bellows":
            {
                uint kid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedAetherKilnId;
                if (args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float rateHz))
                {
                    _pendingAetherKilnRequests.Enqueue(new AetherKilnCommandRequest(
                        AetherKilnCommandKind.SetBellowsRate, kid, SVector3.Zero, AetherKilnDraftDiscipline.TwinBellowsSteady, AetherKilnQuartzCharge.Empty, rateHz, 0.0f));
                    _commandChat?.AddLogMessage($"[color=#ffba7a]Queued twin runic bellows rate ({rateHz:F2}Hz) on kiln #{kid}.[/color]");
                }
                else
                {
                    _pendingAetherKilnRequests.Enqueue(new AetherKilnCommandRequest(
                        AetherKilnCommandKind.PumpBellows, kid, SVector3.Zero, AetherKilnDraftDiscipline.TwinBellowsSteady, AetherKilnQuartzCharge.Empty, 0.92f, 0.0f));
                    _commandChat?.AddLogMessage($"[color=#ffba7a]Queued runic bellows surge pump on kiln #{kid}.[/color]");
                }
                return true;
            }

            case "discipline":
            {
                uint kid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedAetherKilnId;
                AetherKilnDraftDiscipline disc = args.Length >= 4 ? ParseKilnDiscipline(args[3]) : AetherKilnDraftDiscipline.TwinBellowsSteady;
                _pendingAetherKilnRequests.Enqueue(new AetherKilnCommandRequest(
                    AetherKilnCommandKind.SetDiscipline, kid, SVector3.Zero, disc, AetherKilnQuartzCharge.Empty, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffba7a]Queued kiln draft discipline [{disc}] on kiln #{kid}.[/color]");
                return true;
            }

            case "charge":
            {
                uint kid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedAetherKilnId;
                AetherKilnQuartzCharge charge = args.Length >= 4 ? ParseQuartzCharge(args[3]) : AetherKilnQuartzCharge.AetherQuartz;
                float massKg = args.Length >= 5 && float.TryParse(args[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedMass)
                    ? parsedMass
                    : AetherKilnRetortEngine.DefaultCrucibleChargeKg;
                _pendingAetherKilnRequests.Enqueue(new AetherKilnCommandRequest(
                    AetherKilnCommandKind.LoadCharge, kid, SVector3.Zero, AetherKilnDraftDiscipline.TwinBellowsSteady, charge, massKg, 1460.0f));
                _commandChat?.AddLogMessage($"[color=#ffd27f]Queued quartz-glass retort charge ({charge}, {massKg:F1}kg) on kiln #{kid}.[/color]");
                return true;
            }

            case "tap":
            {
                uint kid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedAetherKilnId;
                float durationSec = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedDur)
                    ? parsedDur
                    : 3.2f;
                _pendingAetherKilnRequests.Enqueue(new AetherKilnCommandRequest(
                    AetherKilnCommandKind.TriggerSlagTap, kid, SVector3.Zero, AetherKilnDraftDiscipline.SlagTapPurge, AetherKilnQuartzCharge.Empty, durationSec, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ff8a4d]Queued vitrified glaze slag tap pour ({durationSec:F1}s) on kiln #{kid}.[/color]");
                return true;
            }

            case "anneal":
            {
                uint kid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedAetherKilnId;
                float intensity = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedInt)
                    ? parsedInt
                    : 0.90f;
                _pendingAetherKilnRequests.Enqueue(new AetherKilnCommandRequest(
                    AetherKilnCommandKind.TriggerAnneal, kid, SVector3.Zero, AetherKilnDraftDiscipline.AnnealQuenchCycle, AetherKilnQuartzCharge.Empty, intensity, 0.0f));
                _commandChat?.AddLogMessage($"[color=#9be4ff]Queued thermal shock anneal wave (Intensity={intensity:P0}) on kiln #{kid}.[/color]");
                return true;
            }

            case "stoke":
            {
                uint kid = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedAetherKilnId;
                float heatW = args.Length >= 4 && float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedHeat)
                    ? parsedHeat
                    : 58000.0f;
                _pendingAetherKilnRequests.Enqueue(new AetherKilnCommandRequest(
                    AetherKilnCommandKind.StokeBurner, kid, SVector3.Zero, AetherKilnDraftDiscipline.TwinBellowsSteady, AetherKilnQuartzCharge.Empty, heatW, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ff9e66]Queued hearth stoking ({heatW * 0.001f:F1}kW) on kiln #{kid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = args.Length >= 3 && uint.TryParse(args[2], out uint parsedId) ? parsedId : _inspectedAetherKilnId;
                _inspectedAetherKilnId = targetId;
                AetherKilnRetortSnapshot snap = LatestAetherKilnRetortSnapshot;
                if (TryFindAetherKilnInSnapshot(snap, targetId, out AetherKilnRetortNode k))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#ff9e66]Aether Kiln Retort #{k.KilnId} [{k.OperationalState} | {k.DraftDiscipline}] " +
                        $"Dome={k.DomeTempK:F0}K ({k.DomeTempC:F0}C, Lining {k.RefractoryLiningIntegrity01:P0}) | " +
                        $"Bellows={k.BellowsCycleHz:F2}Hz Draft={k.DraftAirflowKgPerSec:F2}kg/s Chimney={k.ChimneyDraftVelocityMps:F1}m/s ({k.UpdraftConvectionWatts * 0.001f:F1}kW) | " +
                        $"Crucible={k.QuartzCharge} {k.CrucibleTempK:F0}K (Melt {k.CrucibleMeltFraction01:P0}, Visc {k.CrucibleViscosityPaS:F0}Pa*s) Yield={k.RetortDistillateYieldKg:F2}kg | " +
                        $"Slag={k.SlagPoolMassKg:F2}kg (Tapped {k.TotalSlagTappedKg:F2}kg) | AnnealWaves={k.AnnealWaveCount}[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Aether kiln retort #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingAetherKilnRequests.Enqueue(new AetherKilnCommandRequest(
                    AetherKilnCommandKind.Reset, 0u, SVector3.Zero, AetherKilnDraftDiscipline.BankedEmbers, AetherKilnQuartzCharge.Empty, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued aether kiln retorts reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /kiln | /retort [status|spawn [silica|quartz|obsidian|starlight|glaze] [heat_w]|bellows [id] [rate_hz]|discipline [id] [banked|steady|gale|slagtap|anneal]|charge [id] [type] [kg]|tap [id] [sec]|anneal [id] [0..1]|stoke [id] [heat_w]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindAetherKilnInSnapshot(
        AetherKilnRetortSnapshot snap,
        uint kilnId,
        out AetherKilnRetortNode found)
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

    private void ApplyAetherKilnCommandLocked(AetherKilnCommandRequest req)
    {
        if (_aetherKilnEngine == null) return;
        switch (req.Kind)
        {
            case AetherKilnCommandKind.Spawn:
            {
                SeedAetherKilnRetortVoxels(req.Position);
                uint id = _aetherKilnEngine.RegisterKiln(
                    req.Position,
                    facingYawRad: -0.35f,
                    quartzCharge: req.Charge,
                    crucibleChargeMassKg: req.FloatB,
                    baseBurnerHeatWatts: req.FloatA,
                    initialDomeTempK: 1480.0f,
                    initialCrucibleTempK: 1440.0f,
                    bellowsCycleHz: AetherKilnRetortEngine.DefaultBellowsCycleHz,
                    chimneyHeightMeters: AetherKilnRetortEngine.DefaultChimneyHeightMeters,
                    draftDiscipline: req.Discipline);
                if (id != 0u) _inspectedAetherKilnId = id;
                break;
            }
            case AetherKilnCommandKind.SetDiscipline:
                _aetherKilnEngine.SetDraftDiscipline(req.KilnId, req.Discipline);
                break;
            case AetherKilnCommandKind.SetBellowsRate:
                _aetherKilnEngine.SetBellowsRate(req.KilnId, req.FloatA);
                break;
            case AetherKilnCommandKind.PumpBellows:
                _aetherKilnEngine.PumpRunicBellows(req.KilnId, req.FloatA);
                break;
            case AetherKilnCommandKind.StokeBurner:
                _aetherKilnEngine.StokeKilnBurner(req.KilnId, req.FloatA);
                break;
            case AetherKilnCommandKind.LoadCharge:
                _aetherKilnEngine.LoadQuartzCharge(req.KilnId, req.Charge, req.FloatA, req.FloatB);
                break;
            case AetherKilnCommandKind.TriggerSlagTap:
                _aetherKilnEngine.TriggerSlagTap(req.KilnId, req.FloatA);
                break;
            case AetherKilnCommandKind.TriggerAnneal:
                _aetherKilnEngine.TriggerAnnealShockWave(req.KilnId, req.FloatA);
                break;
            case AetherKilnCommandKind.Reset:
                _aetherKilnEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralAetherKilnAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void SeedAetherKilnRetortVoxels(SVector3 anchor)
    {
        if (_voxelWorld == null) return;

        int bx = (int)MathF.Floor(anchor.X);
        int by = (int)MathF.Floor(anchor.Y);
        int bz = (int)MathF.Floor(anchor.Z);

        // Refractory clay-brick & basalt foundation plinth under kiln hearth
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                MaterialId padMat = (dx == 0 && dz == 0) ? MaterialId.RockQuartzite : MaterialId.SoilClay;
                _voxelWorld.SetVoxel(bx + dx, by - 1, bz + dz, CoreVoxel.CreateArchitectural(padMat, 520));
            }
        }

        // Slag tap catch-basin rim at +X
        if (_voxelWorld.GetVoxel(bx + 2, by - 1, bz).IsAir)
        {
            _voxelWorld.SetVoxel(bx + 2, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.RockBasalt, 380));
        }

        RequestRemesh(RemeshWriter.Construction);
    }

    private static AetherKilnDraftDiscipline ParseKilnDiscipline(string token) => token.ToLowerInvariant() switch
    {
        "banked" or "idle" or "off" => AetherKilnDraftDiscipline.BankedEmbers,
        "gale" or "forced" or "high" => AetherKilnDraftDiscipline.ForcedGaleDraft,
        "slagtap" or "tap" or "purge" => AetherKilnDraftDiscipline.SlagTapPurge,
        "anneal" or "quench" => AetherKilnDraftDiscipline.AnnealQuenchCycle,
        _ => AetherKilnDraftDiscipline.TwinBellowsSteady
    };

    private static AetherKilnQuartzCharge ParseQuartzCharge(string token) => token.ToLowerInvariant() switch
    {
        "empty" or "none" => AetherKilnQuartzCharge.Empty,
        "silica" or "sand" => AetherKilnQuartzCharge.RawSilicaSand,
        "obsidian" or "frit" => AetherKilnQuartzCharge.ObsidianFrit,
        "starlight" or "crystal" => AetherKilnQuartzCharge.StarlightCrystal,
        "glaze" or "runic" => AetherKilnQuartzCharge.RunicGlaze,
        _ => AetherKilnQuartzCharge.AetherQuartz
    };
}
