using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreSiphonFrame = Chimera.Core.Physics.MagmaSiphonWheelSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="MagmaSiphonWheelEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, stamps real basalt siphon masonry
/// and magma sump voxels into <see cref="VoxelWorld"/>, resolves Hero physical paddlewheel/plinth/plume
/// collisions, renders strict CW-wound procedural <see cref="ArrayMesh"/> basalt siphon channels,
/// molten magma siphon streams, slag-crusted stone paddlewheels, basalt heat-exchanger stacks,
/// angled obsidian slag flumes, sliding obsidian slag shards, and rising thermal plumes using
/// procedural bump-mapped <see cref="ShaderMaterial"/>s (<c>cull_back</c>, <c>depth_draw_opaque</c>,
/// <c>CastShadow = On</c>), displays per-wheel <see cref="Label3D"/> readouts, and handles
/// <c>/siphon</c> / <c>/magmawheel</c> Command Chat verbs.
/// </summary>
public partial class MainWorld
{
    private const int MagmaWheelPaddleCount = 8;

    private enum MagmaSiphonCommandKind : byte
    {
        Spawn = 0,
        SetDiscipline = 1,
        SetValve = 2,
        SetTemp = 3,
        TriggerShed = 4,
        SetBrake = 5,
        SetMaxSpeed = 6,
        Reset = 7
    }

    private readonly record struct MagmaSiphonCommandRequest(
        MagmaSiphonCommandKind Kind,
        uint WheelId,
        SVector3 Position,
        MagmaSiphonDiscipline Discipline,
        float FloatA,
        float FloatB,
        bool FlagA);

    private readonly object _magmaSiphonLock = new();
    private MagmaSiphonWheelEngine? _magmaSiphonWheelEngine;
    private readonly MagmaSiphonWheelSnapshot _magmaSiphonFallbackSnapshot = new();
    private readonly ConcurrentQueue<MagmaSiphonCommandRequest> _pendingMagmaSiphonRequests = new();
    private bool _magmaSiphonInitialized;
    private uint _inspectedMagmaSiphonWheelId = 1u;
    private ulong _lastMagmaSiphonHeroCollisionTick = ulong.MaxValue;

    private Node3D? _magmaSiphonRoot;
    private ArrayMesh? _siphonChannelWeirMesh;
    private ArrayMesh? _siphonMagmaStreamMesh;
    private ArrayMesh? _siphonPaddleWheelMesh;
    private ArrayMesh? _siphonHeatExchangerMesh;
    private ArrayMesh? _siphonSlagFlumeMesh;
    private ArrayMesh? _siphonSlagShardMesh;
    private ArrayMesh? _siphonExchangerPlumeMesh;

    private readonly ShaderMaterial?[] _siphonChannelMaterials = new ShaderMaterial?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly ShaderMaterial?[] _siphonMagmaMaterials = new ShaderMaterial?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly ShaderMaterial?[] _siphonWheelMaterials = new ShaderMaterial?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly ShaderMaterial?[] _siphonExchangerMaterials = new ShaderMaterial?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly ShaderMaterial?[] _siphonFlumeMaterials = new ShaderMaterial?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly ShaderMaterial?[] _siphonPlumeMaterials = new ShaderMaterial?[MagmaSiphonWheelEngine.MaxPlumes];
    private readonly ShaderMaterial?[] _siphonShardMaterials = new ShaderMaterial?[MagmaSiphonWheelEngine.MaxShards];

    private readonly Node3D?[] _siphonNodeRoots = new Node3D?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _siphonChannelMeshes = new MeshInstance3D?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _siphonMagmaMeshes = new MeshInstance3D?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _siphonWheelMeshes = new MeshInstance3D?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _siphonExchangerMeshes = new MeshInstance3D?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _siphonFlumeMeshes = new MeshInstance3D?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly OmniLight3D?[] _siphonMagmaLights = new OmniLight3D?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly Label3D?[] _siphonLabels = new Label3D?[MagmaSiphonWheelEngine.MaxWheels];
    private readonly MeshInstance3D?[] _siphonPlumeMeshes = new MeshInstance3D?[MagmaSiphonWheelEngine.MaxPlumes];
    private readonly MeshInstance3D?[] _siphonShardMeshes = new MeshInstance3D?[MagmaSiphonWheelEngine.MaxShards];

    private ulong _lastMagmaSiphonLabelRefreshTick = ulong.MaxValue;
    private ulong _lastMagmaSiphonAcousticTick = ulong.MaxValue;
    private uint _lastMagmaSiphonInspectedRenderId = uint.MaxValue;

    private const float SiphonLabelDistSq = 32.0f * 32.0f;
    private const float SiphonNearDistSq = 48.0f * 48.0f;
    private const float SiphonFarDistSq = 96.0f * 96.0f;

    private struct MagmaSiphonLabelKey : IEquatable<MagmaSiphonLabelKey>
    {
        public uint WheelId;
        public int State;
        public int Discipline;
        public bool Inspected;
        public bool Anchored;
        public int HeadKPaX10;
        public int MagmaTempK;
        public int FlowX10;
        public int ValvePct;
        public int SpinX100;
        public int ShaftW;
        public int ExchKjX10;
        public int PlumeDraftX10;
        public int SlagMmX10;
        public int SlagState;
        public int SlagShedX10;
        public uint ShardCount;

        public readonly bool Equals(MagmaSiphonLabelKey o) =>
            WheelId == o.WheelId && State == o.State && Discipline == o.Discipline &&
            Inspected == o.Inspected && Anchored == o.Anchored &&
            HeadKPaX10 == o.HeadKPaX10 && MagmaTempK == o.MagmaTempK && FlowX10 == o.FlowX10 &&
            ValvePct == o.ValvePct && SpinX100 == o.SpinX100 && ShaftW == o.ShaftW &&
            ExchKjX10 == o.ExchKjX10 && PlumeDraftX10 == o.PlumeDraftX10 &&
            SlagMmX10 == o.SlagMmX10 && SlagState == o.SlagState &&
            SlagShedX10 == o.SlagShedX10 && ShardCount == o.ShardCount;
    }

    private struct MagmaSiphonRenderCache
    {
        public bool HasRendered;
        public byte LastLodTier;
        public GVector3 RootPos;
        public float RootYaw;
        public bool WheelPosSet;
        public float WheelAngle;
        public float WheelScale;
        public float MagmaScaleY;
        public float BrakeFloat;
        public bool LabelPosSet;
        public bool HasLabelKey;
        public MagmaSiphonLabelKey LabelKey;
    }

    private struct MagmaSiphonPlumeRenderCache
    {
        public bool HasRendered;
        public GVector3 Origin;
        public GVector3 Scale;
        public float IsSurge;
    }

    private struct MagmaSiphonShardRenderCache
    {
        public bool HasRendered;
        public GVector3 Pos;
        public GVector3 Rot;
        public GVector3 Scale;
    }

    private readonly MagmaSiphonRenderCache[] _siphonRenderCaches = new MagmaSiphonRenderCache[MagmaSiphonWheelEngine.MaxWheels];
    private readonly MagmaSiphonPlumeRenderCache[] _siphonPlumeCaches = new MagmaSiphonPlumeRenderCache[MagmaSiphonWheelEngine.MaxPlumes];
    private readonly MagmaSiphonShardRenderCache[] _siphonShardCaches = new MagmaSiphonShardRenderCache[MagmaSiphonWheelEngine.MaxShards];

    private static bool SiphonVecNear(in GVector3 a, in GVector3 b, float eps = 1e-4f) =>
        MathF.Abs(a.X - b.X) <= eps && MathF.Abs(a.Y - b.Y) <= eps && MathF.Abs(a.Z - b.Z) <= eps;

    public DoubleBufferedSnapshot<MagmaSiphonWheelSnapshot>? MagmaSiphonWheelSnapshotBuffer =>
        _magmaSiphonWheelEngine?.SnapshotBuffer;

    public MagmaSiphonWheelSnapshot LatestMagmaSiphonWheelSnapshot =>
        _magmaSiphonWheelEngine?.SnapshotBuffer.Current ?? _magmaSiphonFallbackSnapshot;

    public void InitMagmaSiphonWheels()
    {
        SVector3 anchorPrime = ResolveProceduralMagmaSiphonAnchor(
            _shelterCenterPos.X - 13.5f,
            _shelterCenterPos.Z - 9.5f);
        SVector3 anchorTwin = ResolveProceduralMagmaSiphonAnchor(
            _shelterCenterPos.X - 18.0f,
            _shelterCenterPos.Z - 6.0f);

        lock (_magmaSiphonLock)
        {
            _magmaSiphonWheelEngine ??= new MagmaSiphonWheelEngine();
            _magmaSiphonWheelEngine.Reset();
            _magmaSiphonWheelEngine.AttachFluxBus(_causalFluxBus);
            _magmaSiphonWheelEngine.AttachUnifiedField(_unifiedPotentialField);
            _magmaSiphonWheelEngine.AttachDfThermodynamics(
                _workOrderDfThermo,
                new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            StampMagmaSiphonFoundationVoxels(anchorPrime);
            StampMagmaSiphonFoundationVoxels(anchorTwin);

            uint idPrime = _magmaSiphonWheelEngine.RegisterWheel(
                anchorPrime,
                facingYawRad: 0.25f,
                wheelRadiusMeters: 1.15f,
                wheelMassKg: 720.0f,
                initialMagmaTempK: 1450.0f,
                siphonValveAperture01: 0.88f,
                targetMaxAngularVelRadPerSec: 5.5f,
                discipline: MagmaSiphonDiscipline.RunestoneWeir);

            _magmaSiphonWheelEngine.RegisterWheel(
                anchorTwin,
                facingYawRad: -0.45f,
                wheelRadiusMeters: 1.30f,
                wheelMassKg: 840.0f,
                initialMagmaTempK: 1525.0f,
                siphonValveAperture01: 0.94f,
                targetMaxAngularVelRadPerSec: 6.4f,
                discipline: MagmaSiphonDiscipline.AutoSlagPulse);

            if (idPrime != 0u) _inspectedMagmaSiphonWheelId = idPrime;

            _magmaSiphonWheelEngine.Step(
                0UL,
                _voxelWorld,
                _unifiedPotentialField,
                _workOrderDfThermo,
                _causalFluxBus);
            _magmaSiphonInitialized = true;
        }
    }

    public void StepMagmaSiphonWheels(ulong microTick)
    {
        if (!_magmaSiphonInitialized)
        {
            InitMagmaSiphonWheels();
        }

        lock (_magmaSiphonLock)
        {
            if (_magmaSiphonWheelEngine == null) return;

            while (_pendingMagmaSiphonRequests.TryDequeue(out MagmaSiphonCommandRequest req))
            {
                ApplyMagmaSiphonCommandLocked(req);
            }

            _magmaSiphonWheelEngine.Step(
                microTick,
                _voxelWorld,
                _unifiedPotentialField,
                _workOrderDfThermo,
                _causalFluxBus);

            if (_lastMagmaSiphonHeroCollisionTick != microTick)
            {
                _lastMagmaSiphonHeroCollisionTick = microTick;
                lock (_heroInputLock)
                {
                    bool grounded = _heroKinematicBody.IsGrounded;
                    if (_magmaSiphonWheelEngine.ResolveHeroCollision(
                            ref _heroKinematicBody.Position,
                            ref _heroKinematicBody.Velocity,
                            ref grounded,
                            heroRadius: _heroKinematicBody.HalfExtents.X,
                            heroHeight: _heroKinematicBody.HalfExtents.Y * 2.0f,
                            microTickIndex: microTick))
                    {
                        if (grounded)
                        {
                            _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
                        }
                        else
                        {
                            _heroKinematicBody.Flags &= ~KinematicCollisionFlags.Grounded;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Direct Hero physics hook for <c>MainWorld.HeroPhysics.cs</c> when stepping
    /// <see cref="AabbVoxelCollider"/> on the presentation thread.
    /// </summary>
    public bool ResolveMagmaSiphonWheelHeroCollision(ref KinematicBodyState heroBody, ulong microTick = 0UL)
    {
        lock (_magmaSiphonLock)
        {
            if (_magmaSiphonWheelEngine == null) return false;
            _lastMagmaSiphonHeroCollisionTick = microTick;
            bool grounded = heroBody.IsGrounded;
            bool changed = _magmaSiphonWheelEngine.ResolveHeroCollision(
                ref heroBody.Position,
                ref heroBody.Velocity,
                ref grounded,
                heroRadius: heroBody.HalfExtents.X,
                heroHeight: heroBody.HalfExtents.Y * 2.0f,
                microTickIndex: microTick);
            if (changed)
            {
                if (grounded) heroBody.Flags |= KinematicCollisionFlags.Grounded;
                else heroBody.Flags &= ~KinematicCollisionFlags.Grounded;
            }
            return changed;
        }
    }

    public void RenderMagmaSiphonWheels()
    {
        MagmaSiphonWheelSnapshot snap = LatestMagmaSiphonWheelSnapshot;
        if (!snap.Initialized) return;

        EnsureMagmaSiphonVisualRoot();
        if (_magmaSiphonRoot == null ||
            _siphonChannelWeirMesh == null ||
            _siphonMagmaStreamMesh == null ||
            _siphonPaddleWheelMesh == null ||
            _siphonHeatExchangerMesh == null ||
            _siphonSlagFlumeMesh == null ||
            _siphonSlagShardMesh == null ||
            _siphonExchangerPlumeMesh == null)
        {
            return;
        }

        bool wantRootVisible = !_isPaused && snap.WheelCount > 0;
        if (_magmaSiphonRoot.Visible != wantRootVisible)
        {
            _magmaSiphonRoot.Visible = wantRootVisible;
        }
        if (!wantRootVisible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * MagmaSiphonWheelEngine.FixedDeltaTime;
        bool refreshLabels = _lastMagmaSiphonLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastMagmaSiphonLabelRefreshTick >= 15UL ||
                             _lastMagmaSiphonInspectedRenderId != _inspectedMagmaSiphonWheelId;
        if (refreshLabels)
        {
            _lastMagmaSiphonLabelRefreshTick = tick;
            _lastMagmaSiphonInspectedRenderId = _inspectedMagmaSiphonWheelId;
        }

        bool injectAcoustics = _volumetricAcoustics != null &&
                               (_lastMagmaSiphonAcousticTick == ulong.MaxValue ||
                                tick - _lastMagmaSiphonAcousticTick >= 8UL);
        if (injectAcoustics)
        {
            _lastMagmaSiphonAcousticTick = tick;
        }

        GVector3 camPos = (_cameraController?.Camera is { } cam && GodotObject.IsInstanceValid(cam) && cam.IsInsideTree())
            ? cam.GlobalPosition
            : (_cameraController?.HeroPosition ?? GVector3.Zero);

        for (int i = 0; i < MagmaSiphonWheelEngine.MaxWheels; i++)
        {
            bool active = i < snap.WheelCount && snap.Wheels[i].IsActive != 0;
            if (!active)
            {
                if (_siphonNodeRoots[i] != null && _siphonNodeRoots[i]!.Visible)
                {
                    _siphonNodeRoots[i]!.Visible = false;
                }
                _siphonRenderCaches[i].HasRendered = false;
                _siphonRenderCaches[i].HasLabelKey = false;
                continue;
            }

            ref readonly MagmaSiphonWheelNode w = ref snap.Wheels[i];
            ref MagmaSiphonRenderCache cache = ref _siphonRenderCaches[i];

            if (injectAcoustics && w.AcousticPowerWatts > 0.001f && _volumetricAcoustics != null)
            {
                int gx = (int)MathF.Floor(w.Position.X) - (int)_shelterCenterPos.X + (_volumetricAcoustics.DimX / 2);
                int gy = (int)MathF.Floor(w.Position.Y + 1.8f) - (int)_shelterCenterPos.Y + (_volumetricAcoustics.DimY / 2);
                int gz = (int)MathF.Floor(w.Position.Z) - (int)_shelterCenterPos.Z + (_volumetricAcoustics.DimZ / 2);
                if (gx >= 0 && gx < _volumetricAcoustics.DimX &&
                    gy >= 0 && gy < _volumetricAcoustics.DimY &&
                    gz >= 0 && gz < _volumetricAcoustics.DimZ)
                {
                    float impulsePa = Math.Clamp(MathF.Sqrt(w.AcousticPowerWatts) * 3.8f, 0.05f, 12.0f);
                    _volumetricAcoustics.InjectImpulse(gx, gy, gz, impulsePa);
                }
            }

            GVector3 worldPos = new GVector3(w.Position.X, w.Position.Y, w.Position.Z);
            float distSq = worldPos.DistanceSquaredTo(camPos);
            byte lodTier = distSq <= SiphonNearDistSq ? (byte)0 : (distSq <= SiphonFarDistSq ? (byte)1 : (byte)2);

            bool shouldUpdateVisuals = !cache.HasRendered ||
                                       lodTier != cache.LastLodTier ||
                                       lodTier == 0 ||
                                       (lodTier == 1 && ((tick + (ulong)i) & 7UL) == 0UL) ||
                                       (lodTier == 2 && ((tick + (ulong)i) % 12UL) == 0UL);
            if (!shouldUpdateVisuals)
            {
                continue;
            }

            EnsureMagmaSiphonVisual(i);

            Node3D root = _siphonNodeRoots[i]!;
            MeshInstance3D wheelMesh = _siphonWheelMeshes[i]!;
            MeshInstance3D magmaMesh = _siphonMagmaMeshes[i]!;
            OmniLight3D magmaLight = _siphonMagmaLights[i]!;
            ShaderMaterial channelMat = _siphonChannelMaterials[i]!;
            ShaderMaterial magmaMat = _siphonMagmaMaterials[i]!;
            ShaderMaterial wheelMat = _siphonWheelMaterials[i]!;
            ShaderMaterial exchangerMat = _siphonExchangerMaterials[i]!;
            ShaderMaterial flumeMat = _siphonFlumeMaterials[i]!;
            Label3D label = _siphonLabels[i]!;

            if (!root.Visible) root.Visible = true;
            if (!cache.HasRendered || !SiphonVecNear(cache.RootPos, worldPos))
            {
                root.GlobalPosition = worldPos;
                cache.RootPos = worldPos;
            }
            if (!cache.HasRendered || MathF.Abs(cache.RootYaw - w.FacingYawRad) > 1e-4f)
            {
                root.Rotation = new GVector3(0.0f, w.FacingYawRad, 0.0f);
                cache.RootYaw = w.FacingYawRad;
            }

            float wheelScale = w.PaddleWheelRadiusMeters / MagmaSiphonWheelEngine.DefaultWheelRadiusMeters;
            if (!cache.WheelPosSet)
            {
                wheelMesh.Position = new GVector3(0.0f, 1.95f, 0.0f);
                cache.WheelPosSet = true;
            }
            if (!cache.HasRendered || MathF.Abs(cache.WheelAngle - w.WheelAngleRad) > 1e-4f)
            {
                wheelMesh.Rotation = new GVector3(0.0f, 0.0f, -w.WheelAngleRad);
                cache.WheelAngle = w.WheelAngleRad;
            }
            if (!cache.HasRendered || MathF.Abs(cache.WheelScale - wheelScale) > 1e-4f)
            {
                wheelMesh.Scale = new GVector3(wheelScale, wheelScale, 1.0f);
                cache.WheelScale = wheelScale;
            }

            bool wantMagma = w.FlumeLevel01 > 0.03f;
            if (magmaMesh.Visible != wantMagma) magmaMesh.Visible = wantMagma;
            if (wantMagma)
            {
                float magmaScaleY = Math.Clamp(0.45f + (0.65f * w.FlumeLevel01), 0.35f, 1.15f);
                if (!cache.HasRendered || MathF.Abs(cache.MagmaScaleY - magmaScaleY) > 1e-4f)
                {
                    magmaMesh.Scale = new GVector3(1.0f, magmaScaleY, 1.0f);
                    cache.MagmaScaleY = magmaScaleY;
                }
            }

            float heat01 = Math.Clamp((w.ReservoirMagmaTempK - 900.0f) / 700.0f, 0.0f, 1.0f);
            float flow01 = Math.Clamp(w.SiphonJetVelocityMps / 7.5f, 0.0f, 1.0f);
            float viscosity01 = Math.Clamp(w.MagmaViscosityPaS / 65.0f, 0.0f, 1.0f);
            float slag01 = w.SlagCrustLoad01;
            float exchange01 = Math.Clamp(w.HeatExchangedWatts / 12000.0f, 0.0f, 1.0f);

            channelMat.SetShaderParameter(ApparatusUniforms.Get("u_flow01"), flow01);
            channelMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), heat01);
            channelMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (w.WheelId * 0.25f));

            magmaMat.SetShaderParameter(ApparatusUniforms.Get("u_flow01"), flow01);
            magmaMat.SetShaderParameter(ApparatusUniforms.Get("u_viscosity01"), viscosity01);
            magmaMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), heat01);
            magmaMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (w.WheelId * 0.35f));

            float brakeFloat = w.BrakeEngaged != 0 ? 1.0f : 0.0f;
            wheelMat.SetShaderParameter(ApparatusUniforms.Get("u_slag01"), slag01);
            wheelMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), heat01);
            if (!cache.HasRendered || MathF.Abs(cache.BrakeFloat - brakeFloat) > 1e-4f)
            {
                wheelMat.SetShaderParameter(ApparatusUniforms.Get("u_brake01"), brakeFloat);
                cache.BrakeFloat = brakeFloat;
            }
            wheelMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (w.WheelId * 0.45f));

            exchangerMat.SetShaderParameter(ApparatusUniforms.Get("u_exchange01"), exchange01);
            exchangerMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), heat01);
            exchangerMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (w.WheelId * 0.55f));

            flumeMat.SetShaderParameter(ApparatusUniforms.Get("u_slag_flow01"), Math.Clamp(w.SlagChiselPulse01 + (slag01 * 0.35f), 0.0f, 1.0f));
            flumeMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), heat01);
            flumeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (w.WheelId * 0.65f));

            bool wantLight = lodTier < 2 && heat01 > 0.12f && w.IsWaterQuenched == 0;
            if (magmaLight.Visible != wantLight) magmaLight.Visible = wantLight;
            if (wantLight)
            {
                float pulse = 0.90f + (0.10f * MathF.Sin((simTimeSec * 7.2f) + w.WheelId));
                magmaLight.LightColor = new GColor(0.95f, 0.28f, 0.05f).Lerp(new GColor(1.00f, 0.72f, 0.24f), heat01);
                magmaLight.LightEnergy = (0.45f + (2.15f * heat01 * (0.35f + (0.65f * flow01)))) * pulse;
            }

            bool nearForLabel = distSq <= SiphonLabelDistSq;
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
                MagmaSiphonLabelKey nextKey = new()
                {
                    WheelId = w.WheelId,
                    State = (int)w.OperationalState,
                    Discipline = (int)w.Discipline,
                    Inspected = w.WheelId == _inspectedMagmaSiphonWheelId,
                    Anchored = w.IsAnchoredInBasalt != 0,
                    HeadKPaX10 = (int)MathF.Round(w.ConvectionHeadPressureKPa * 10.0f),
                    MagmaTempK = (int)MathF.Round(w.ReservoirMagmaTempK),
                    FlowX10 = (int)MathF.Round(w.MagmaMassFlowKgPerSec * 10.0f),
                    ValvePct = (int)MathF.Round(w.SiphonValveAperture01 * 100.0f),
                    SpinX100 = (int)MathF.Round(w.AngularVelocityRadPerSec * 100.0f),
                    ShaftW = (int)MathF.Round(w.ShaftPowerWatts),
                    ExchKjX10 = (int)MathF.Round(w.HeatExchangedWatts * 0.01f),
                    PlumeDraftX10 = (int)MathF.Round(w.PlumeDraftVelocityMps * 10.0f),
                    SlagMmX10 = (int)MathF.Round(w.SlagCrustThicknessMm * 10.0f),
                    SlagState = (int)w.SlagState,
                    SlagShedX10 = (int)MathF.Round(w.TotalObsidianSlagShedKg * 10.0f),
                    ShardCount = w.SlagShardCountShed
                };
                if (!cache.HasLabelKey || !cache.LabelKey.Equals(nextKey))
                {
                    cache.LabelKey = nextKey;
                    cache.HasLabelKey = true;
                    string inspectTag = nextKey.Inspected ? " [INSPECTED]" : string.Empty;
                    string anchorTag = nextKey.Anchored ? "BASALT-SEATED" : "LOOSE-BED";
                    label.Text =
                        $"MAGMA SIPHON WHEEL #{w.WheelId} [{w.OperationalState} | {w.Discipline}]{inspectTag}\n" +
                        $"Head={w.ConvectionHeadPressureKPa:F1}kPa | Magma={w.ReservoirMagmaTempK:F0}K ({w.MagmaMassFlowKgPerSec:F1}kg/s) | Valve={w.SiphonValveAperture01:P0} | {anchorTag}\n" +
                        $"Wheel={w.AngularVelocityRadPerSec:F2}rad/s | Power={w.ShaftPowerWatts:F0}W | Exchanger={w.HeatExchangedWatts * 0.001f:F1}kJ/s (Plume {w.PlumeDraftVelocityMps:F1}m/s)\n" +
                        $"ObsidianSlag={w.SlagCrustThicknessMm:F1}mm [{w.SlagState}] | Shed={w.TotalObsidianSlagShedKg:F1}kg ({w.SlagShardCountShed} shards)";
                }
            }

            cache.HasRendered = true;
            cache.LastLodTier = lodTier;
        }

        // Render Basalt Heat-Exchanger Thermal Plumes
        for (int p = 0; p < MagmaSiphonWheelEngine.MaxPlumes; p++)
        {
            bool activePlume = p < snap.PlumeCount && snap.Plumes[p].IsActive != 0;
            if (!activePlume)
            {
                if (_siphonPlumeMeshes[p] != null && _siphonPlumeMeshes[p]!.Visible)
                {
                    _siphonPlumeMeshes[p]!.Visible = false;
                }
                _siphonPlumeCaches[p].HasRendered = false;
                continue;
            }

            ref readonly BasaltExchangerPlumeNode plume = ref snap.Plumes[p];
            GVector3 origin = new GVector3(plume.Origin.X, plume.Origin.Y, plume.Origin.Z);
            float distSq = origin.DistanceSquaredTo(camPos);
            if (distSq > SiphonFarDistSq)
            {
                if (_siphonPlumeMeshes[p] != null && _siphonPlumeMeshes[p]!.Visible)
                {
                    _siphonPlumeMeshes[p]!.Visible = false;
                }
                _siphonPlumeCaches[p].HasRendered = false;
                continue;
            }

            ref MagmaSiphonPlumeRenderCache pCache = ref _siphonPlumeCaches[p];
            if (distSq > SiphonNearDistSq && pCache.HasRendered && ((tick + (ulong)p) & 7UL) != 0UL)
            {
                continue;
            }

            EnsureMagmaSiphonPlumeVisual(p);

            MeshInstance3D plumeMesh = _siphonPlumeMeshes[p]!;
            ShaderMaterial plumeMat = _siphonPlumeMaterials[p]!;
            if (!plumeMesh.Visible) plumeMesh.Visible = true;

            float height = MathF.Max(0.55f, plume.Apex.Y - plume.Origin.Y);
            float radius = MathF.Max(0.32f, plume.RadiusMeters);
            GVector3 scale = new GVector3(radius, height, radius);

            if (!pCache.HasRendered || !SiphonVecNear(pCache.Origin, origin))
            {
                plumeMesh.GlobalPosition = origin;
                pCache.Origin = origin;
            }
            if (!pCache.HasRendered || !SiphonVecNear(pCache.Scale, scale))
            {
                plumeMesh.Scale = scale;
                pCache.Scale = scale;
            }

            float isSurge = plume.IsSurgePlume != 0 ? 1.0f : 0.0f;
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_draft01"), plume.DraftDensity01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), plume.ThermalGlow01);
            if (!pCache.HasRendered || MathF.Abs(pCache.IsSurge - isSurge) > 1e-4f)
            {
                plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_is_surge"), isSurge);
                pCache.IsSurge = isSurge;
            }
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (p * 0.37f));
            pCache.HasRendered = true;
        }

        // Render Shed Obsidian Slag Shards travelling down the angled slag flume
        for (int s = 0; s < MagmaSiphonWheelEngine.MaxShards; s++)
        {
            bool activeShard = s < snap.ShardCount && snap.Shards[s].IsActive != 0;
            if (!activeShard)
            {
                if (_siphonShardMeshes[s] != null && _siphonShardMeshes[s]!.Visible)
                {
                    _siphonShardMeshes[s]!.Visible = false;
                }
                _siphonShardCaches[s].HasRendered = false;
                continue;
            }

            ref readonly ObsidianSlagShardNode shard = ref snap.Shards[s];
            GVector3 pos = new GVector3(shard.WorldPosition.X, shard.WorldPosition.Y, shard.WorldPosition.Z);
            float distSq = pos.DistanceSquaredTo(camPos);
            if (distSq > SiphonFarDistSq)
            {
                if (_siphonShardMeshes[s] != null && _siphonShardMeshes[s]!.Visible)
                {
                    _siphonShardMeshes[s]!.Visible = false;
                }
                _siphonShardCaches[s].HasRendered = false;
                continue;
            }

            ref MagmaSiphonShardRenderCache sCache = ref _siphonShardCaches[s];
            if (distSq > SiphonNearDistSq && sCache.HasRendered && ((tick + (ulong)s) & 7UL) != 0UL)
            {
                continue;
            }

            EnsureObsidianSlagShardVisual(s);

            MeshInstance3D shardMesh = _siphonShardMeshes[s]!;
            ShaderMaterial shardMat = _siphonShardMaterials[s]!;
            if (!shardMesh.Visible) shardMesh.Visible = true;

            float scale = Math.Clamp(0.75f + (shard.MassKg * 0.025f), 0.70f, 1.55f);
            GVector3 rot = new GVector3(shard.AgeSec * 2.4f, shard.AgeSec * 1.7f, 0.0f);
            GVector3 shardScale = new GVector3(scale, scale * 0.72f, scale);

            if (!sCache.HasRendered || !SiphonVecNear(sCache.Pos, pos))
            {
                shardMesh.GlobalPosition = pos;
                sCache.Pos = pos;
            }
            if (!sCache.HasRendered || !SiphonVecNear(sCache.Rot, rot))
            {
                shardMesh.Rotation = rot;
                sCache.Rot = rot;
            }
            if (!sCache.HasRendered || !SiphonVecNear(sCache.Scale, shardScale))
            {
                shardMesh.Scale = shardScale;
                sCache.Scale = shardScale;
            }

            shardMat.SetShaderParameter(ApparatusUniforms.Get("u_glow01"), shard.Glow01);
            shardMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (s * 0.19f));
            sCache.HasRendered = true;
        }
    }

    public string BuildMagmaSiphonWheelsDebugLine()
    {
        MagmaSiphonWheelSnapshot snap = LatestMagmaSiphonWheelSnapshot;
        if (!snap.Initialized) return "Magma Siphon Wheels: Dormant";
        CoreSiphonFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Magma Siphon Wheels: {f.ActiveWheelCount} (Spin:{f.SpinningWheelCount} Shed:{f.SheddingWheelCount} Quench:{f.QuenchedWheelCount}) | " +
            $"Head={f.MeanHeadPressureKPa:F1}kPa (Peak {f.PeakHeadPressureKPa:F1}kPa) | Shaft={f.TotalShaftPowerWatts:F0}W | " +
            $"HeatExch={f.TotalHeatExchangedWatts * 0.001f:F1}kJ/s | ObsidianSlag={f.TotalObsidianSlagShedKg:F1}kg ({f.TotalSlagShardsShed} shards) [/siphon|/magmawheel]");
    }

    public bool TryHandleMagmaSiphonWheelCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;

        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/siphon" && verb != "siphon" && verb != "/magmawheel" && verb != "magmawheel") return false;

        return HandleMagmaSiphonWheelCommand(parts);
    }

    public bool HandleMagmaSiphonWheelCommand(string[] args)
    {
        if (args == null || args.Length == 0) return false;

        if (!_magmaSiphonInitialized)
        {
            InitMagmaSiphonWheels();
        }

        string first = args[0].ToLowerInvariant();
        int offset = (first == "/siphon" || first == "siphon" || first == "/magmawheel" || first == "magmawheel") ? 1 : 0;
        string sub = args.Length > offset ? args[offset].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#ffab66]{BuildMagmaSiphonWheelsDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralMagmaSiphonAnchor(_cameraController.HeroPosition.X - 3.5f, _cameraController.HeroPosition.Z - 3.5f)
                    : ResolveProceduralMagmaSiphonAnchor(_shelterCenterPos.X - 13.5f, _shelterCenterPos.Z - 9.5f);
                float tempK = args.Length > offset + 1 && float.TryParse(args[offset + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedT)
                    ? parsedT
                    : MagmaSiphonWheelEngine.DefaultReservoirMagmaTempK;
                float radius = args.Length > offset + 2 && float.TryParse(args[offset + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedR)
                    ? parsedR
                    : MagmaSiphonWheelEngine.DefaultWheelRadiusMeters;
                _pendingMagmaSiphonRequests.Enqueue(new MagmaSiphonCommandRequest(
                    MagmaSiphonCommandKind.Spawn, 0u, p, MagmaSiphonDiscipline.RunestoneWeir, tempK, radius, false));
                _commandChat?.AddLogMessage($"[color=#ffab66]Queued Magma Siphon Paddlewheel erection (Magma={tempK:F0}K, Radius={radius:F2}m).[/color]");
                return true;
            }

            case "mode":
            case "discipline":
            {
                uint wid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedMagmaSiphonWheelId;
                MagmaSiphonDiscipline disc = args.Length > offset + 2 ? ParseSiphonDiscipline(args[offset + 2]) : MagmaSiphonDiscipline.RunestoneWeir;
                _pendingMagmaSiphonRequests.Enqueue(new MagmaSiphonCommandRequest(
                    MagmaSiphonCommandKind.SetDiscipline, wid, SVector3.Zero, disc, 0.0f, 0.0f, false));
                _commandChat?.AddLogMessage($"[color=#ffab66]Queued siphon discipline [{disc}] on wheel #{wid}.[/color]");
                return true;
            }

            case "valve":
            case "aperture":
            {
                uint wid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedMagmaSiphonWheelId;
                float ap01 = args.Length > offset + 2 && float.TryParse(args[offset + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedAp)
                    ? parsedAp
                    : 0.85f;
                _pendingMagmaSiphonRequests.Enqueue(new MagmaSiphonCommandRequest(
                    MagmaSiphonCommandKind.SetValve, wid, SVector3.Zero, MagmaSiphonDiscipline.RunestoneWeir, ap01, 0.0f, false));
                _commandChat?.AddLogMessage($"[color=#ffab66]Queued magma siphon weir aperture ({ap01:P0}) on wheel #{wid}.[/color]");
                return true;
            }

            case "stoke":
            case "temp":
            {
                uint wid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedMagmaSiphonWheelId;
                float tempK = args.Length > offset + 2 && float.TryParse(args[offset + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedT)
                    ? parsedT
                    : 1580.0f;
                _pendingMagmaSiphonRequests.Enqueue(new MagmaSiphonCommandRequest(
                    MagmaSiphonCommandKind.SetTemp, wid, SVector3.Zero, MagmaSiphonDiscipline.RunestoneWeir, tempK, 0.0f, false));
                _commandChat?.AddLogMessage($"[color=#ff9844]Queued magma sump temperature ({tempK:F0}K) on wheel #{wid}.[/color]");
                return true;
            }

            case "shed":
            case "chisel":
            {
                uint wid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedMagmaSiphonWheelId;
                _pendingMagmaSiphonRequests.Enqueue(new MagmaSiphonCommandRequest(
                    MagmaSiphonCommandKind.TriggerShed, wid, SVector3.Zero, MagmaSiphonDiscipline.RunestoneWeir, 0.0f, 0.0f, false));
                _commandChat?.AddLogMessage($"[color=#d8b4ff]Queued obsidian slag-crust chisel shed on wheel #{wid}.[/color]");
                return true;
            }

            case "brake":
            {
                uint wid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedMagmaSiphonWheelId;
                bool engage = args.Length <= offset + 2 || !args[offset + 2].Equals("off", StringComparison.OrdinalIgnoreCase);
                _pendingMagmaSiphonRequests.Enqueue(new MagmaSiphonCommandRequest(
                    MagmaSiphonCommandKind.SetBrake, wid, SVector3.Zero, MagmaSiphonDiscipline.RunestoneWeir, 0.0f, 0.0f, engage));
                _commandChat?.AddLogMessage($"[color=#ffaa44]Queued stone rim brake ({(engage ? "ENGAGED" : "RELEASED")}) on wheel #{wid}.[/color]");
                return true;
            }

            case "speed":
            {
                uint wid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedMagmaSiphonWheelId;
                float maxOmega = args.Length > offset + 2 && float.TryParse(args[offset + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedSpd)
                    ? parsedSpd
                    : MagmaSiphonWheelEngine.DefaultTargetMaxAngularVelRadPerSec;
                _pendingMagmaSiphonRequests.Enqueue(new MagmaSiphonCommandRequest(
                    MagmaSiphonCommandKind.SetMaxSpeed, wid, SVector3.Zero, MagmaSiphonDiscipline.RunestoneWeir, maxOmega, 0.0f, false));
                _commandChat?.AddLogMessage($"[color=#ffab66]Queued target angular speed ceiling ({maxOmega:F2}rad/s) on wheel #{wid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedMagmaSiphonWheelId;
                _inspectedMagmaSiphonWheelId = targetId;
                MagmaSiphonWheelSnapshot snap = LatestMagmaSiphonWheelSnapshot;
                if (TryFindMagmaSiphonWheelInSnapshot(snap, targetId, out MagmaSiphonWheelNode w))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#ffab66]Magma Siphon Wheel #{w.WheelId} [{w.OperationalState} | {w.Discipline}] " +
                        $"Head={w.ConvectionHeadPressureKPa:F1}kPa Magma={w.ReservoirMagmaTempK:F0}K ({w.MagmaMassFlowKgPerSec:F1}kg/s) Valve={w.SiphonValveAperture01:P0} | " +
                        $"Spin={w.AngularVelocityRadPerSec:F2}rad/s Shaft={w.ShaftPowerWatts:F0}W Exch={w.HeatExchangedWatts * 0.001f:F1}kJ/s | " +
                        $"Slag={w.SlagCrustThicknessMm:F1}mm [{w.SlagState}] TotalShed={w.TotalObsidianSlagShedKg:F1}kg ({w.SlagShardCountShed} shards)[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Magma siphon wheel #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingMagmaSiphonRequests.Enqueue(new MagmaSiphonCommandRequest(
                    MagmaSiphonCommandKind.Reset, 0u, SVector3.Zero, MagmaSiphonDiscipline.RunestoneWeir, 0.0f, 0.0f, false));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued magma siphon wheels reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /siphon [status|spawn [temp_k] [radius_m]|mode [id] [natural|weir|overdrive|autoslag|closed]|valve [id] [0..1]|stoke [id] [temp_k]|shed [id]|brake [id] [on|off]|speed [id] [rad_s]|inspect [id]|reset][/color]");
        return true;
    }

    private void ApplyMagmaSiphonCommandLocked(MagmaSiphonCommandRequest req)
    {
        if (_magmaSiphonWheelEngine == null) return;
        switch (req.Kind)
        {
            case MagmaSiphonCommandKind.Spawn:
            {
                StampMagmaSiphonFoundationVoxels(req.Position);
                uint id = _magmaSiphonWheelEngine.RegisterWheel(
                    req.Position,
                    facingYawRad: 0.0f,
                    wheelRadiusMeters: req.FloatB,
                    wheelMassKg: MagmaSiphonWheelEngine.DefaultWheelMassKg,
                    initialMagmaTempK: req.FloatA,
                    siphonValveAperture01: 0.88f,
                    targetMaxAngularVelRadPerSec: MagmaSiphonWheelEngine.DefaultTargetMaxAngularVelRadPerSec,
                    discipline: req.Discipline);
                if (id != 0u) _inspectedMagmaSiphonWheelId = id;
                break;
            }
            case MagmaSiphonCommandKind.SetDiscipline:
                _magmaSiphonWheelEngine.SetDiscipline(req.WheelId, req.Discipline);
                break;
            case MagmaSiphonCommandKind.SetValve:
                _magmaSiphonWheelEngine.SetValveAperture(req.WheelId, req.FloatA);
                break;
            case MagmaSiphonCommandKind.SetTemp:
                _magmaSiphonWheelEngine.SetReservoirTemp(req.WheelId, req.FloatA);
                break;
            case MagmaSiphonCommandKind.TriggerShed:
                _magmaSiphonWheelEngine.TriggerSlagShed(req.WheelId);
                break;
            case MagmaSiphonCommandKind.SetBrake:
                _magmaSiphonWheelEngine.TriggerManualBrake(req.WheelId, req.FlagA);
                break;
            case MagmaSiphonCommandKind.SetMaxSpeed:
                _magmaSiphonWheelEngine.SetTargetAngularSpeed(req.WheelId, req.FloatA);
                break;
            case MagmaSiphonCommandKind.Reset:
                _magmaSiphonWheelEngine.Reset();
                break;
        }
    }

    private void StampMagmaSiphonFoundationVoxels(SVector3 anchor)
    {
        if (_voxelWorld == null) return;

        int bx = (int)MathF.Floor(anchor.X);
        int by = (int)MathF.Floor(anchor.Y);
        int bz = (int)MathF.Floor(anchor.Z);

        // Basalt masonry plinth collar & subterranean magma siphon sump in VoxelWorld
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                _voxelWorld.SetVoxel(bx + dx, by - 1, bz + dz, CoreVoxel.CreateArchitectural(MaterialId.RockBasalt));
            }
        }
        _voxelWorld.SetVoxel(bx, by - 2, bz, CoreVoxel.CreateFluid(MaterialId.LiquidMagma, temperatureK: 1450, fluidDepth: 7));
        RequestRemesh(RemeshWriter.Construction);
    }

    private SVector3 ResolveProceduralMagmaSiphonAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;

        if (_voxelWorld != null)
        {
            int scanStartY = (int)MathF.Floor(surfaceY) + 4;
            int scanEndY = Math.Max(4, scanStartY - 24);
            for (int y = scanStartY; y >= scanEndY; y--)
            {
                if (_voxelWorld.GetVoxel(vx, y, vz).IsSolid &&
                    _voxelWorld.GetVoxel(vx, y + 1, vz).IsAir &&
                    _voxelWorld.GetVoxel(vx, y + 2, vz).IsAir)
                {
                    return new SVector3(vx + 0.5f, y + 1.0f, vz + 0.5f);
                }
            }
        }

        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private static bool TryFindMagmaSiphonWheelInSnapshot(
        MagmaSiphonWheelSnapshot snap,
        uint wheelId,
        out MagmaSiphonWheelNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.WheelCount, snap.Wheels.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Wheels[i].IsActive != 0 && snap.Wheels[i].WheelId == wheelId)
                {
                    found = snap.Wheels[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private static MagmaSiphonDiscipline ParseSiphonDiscipline(string token) => token.ToLowerInvariant() switch
    {
        "natural" => MagmaSiphonDiscipline.NaturalSiphon,
        "overdrive" or "highhead" => MagmaSiphonDiscipline.HighHeadOverdrive,
        "autoslag" or "slag" or "pulse" => MagmaSiphonDiscipline.AutoSlagPulse,
        "closed" or "off" or "seal" => MagmaSiphonDiscipline.ValveClosed,
        _ => MagmaSiphonDiscipline.RunestoneWeir
    };
}

