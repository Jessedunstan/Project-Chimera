using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreVaneFrame = Chimera.Core.Physics.BasaltUpdraftVaneSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="BasaltUpdraftVaneEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, stamps real basalt chimney
/// hearth voxels into <see cref="VoxelWorld"/>, resolves Hero physical pedestal/vane/updraft
/// collisions, renders strict CW-wound procedural <see cref="ArrayMesh"/> basalt chimney cowls,
/// vertical-axis feathering sail vanes, stone flywheel governor brakes, rune-loom drive shafts,
/// and rising thermal updraft plumes using procedural bump-mapped <see cref="ShaderMaterial"/>s
/// (<c>cull_back</c>, <c>depth_draw_opaque</c>, <c>CastShadow = On</c>), displays per-unit
/// <see cref="Label3D"/> readouts, and handles <c>/vane</c> / <c>/updraft</c> Command Chat verbs.
/// </summary>
public partial class MainWorld
{
    private const int VaneSailBladeCount = 6;

    private enum BasaltUpdraftVaneCommandKind : byte
    {
        Spawn = 0,
        SetGovernor = 1,
        SetAperture = 2,
        SetWeave = 3,
        StokeChimney = 4,
        SetBrake = 5,
        SetMaxSpeed = 6,
        Reset = 7
    }

    private readonly record struct BasaltUpdraftVaneCommandRequest(
        BasaltUpdraftVaneCommandKind Kind,
        uint VaneId,
        SVector3 Position,
        BasaltVaneGovernorMode GovernorMode,
        BasaltLoomWeaveGrade WeaveGrade,
        float FloatA,
        float FloatB,
        bool FlagA);

    private readonly object _basaltVaneLock = new();
    private BasaltUpdraftVaneEngine? _basaltUpdraftVaneEngine;
    private readonly BasaltUpdraftVaneSnapshot _basaltVaneFallbackSnapshot = new();
    private readonly ConcurrentQueue<BasaltUpdraftVaneCommandRequest> _pendingBasaltVaneRequests = new();
    private bool _basaltUpdraftVaneInitialized;
    private uint _inspectedBasaltVaneId = 1u;
    private ulong _lastBasaltVaneHeroCollisionTick = ulong.MaxValue;

    private Node3D? _basaltVaneRoot;
    private ArrayMesh? _vaneChimneyCowlMesh;
    private ArrayMesh? _vaneRotorHubMesh;
    private ArrayMesh? _vaneSailBladeMesh;
    private ArrayMesh? _vaneFlywheelGovernorMesh;
    private ArrayMesh? _vaneRuneLoomMesh;
    private ArrayMesh? _vaneUpdraftPlumeMesh;

    private readonly ShaderMaterial?[] _vaneChimneyMaterials = new ShaderMaterial?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly ShaderMaterial?[] _vaneSailMaterials = new ShaderMaterial?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly ShaderMaterial?[] _vaneFlywheelMaterials = new ShaderMaterial?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly ShaderMaterial?[] _vaneLoomMaterials = new ShaderMaterial?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly ShaderMaterial?[] _vanePlumeMaterials = new ShaderMaterial?[BasaltUpdraftVaneEngine.MaxPlumes];

    private readonly Node3D?[] _vaneNodeRoots = new Node3D?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly MeshInstance3D?[] _vaneChimneyMeshes = new MeshInstance3D?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly Node3D?[] _vaneRotorPivots = new Node3D?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly MeshInstance3D?[] _vaneRotorHubMeshes = new MeshInstance3D?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly MeshInstance3D?[,] _vaneSailBladeMeshes = new MeshInstance3D?[BasaltUpdraftVaneEngine.MaxVanes, VaneSailBladeCount];
    private readonly MeshInstance3D?[] _vaneFlywheelMeshes = new MeshInstance3D?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly MeshInstance3D?[] _vaneLoomMeshes = new MeshInstance3D?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly OmniLight3D?[] _vaneHearthLights = new OmniLight3D?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly Label3D?[] _vaneLabels = new Label3D?[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly MeshInstance3D?[] _vanePlumeMeshes = new MeshInstance3D?[BasaltUpdraftVaneEngine.MaxPlumes];

    private ulong _lastBasaltVaneLabelRefreshTick = ulong.MaxValue;
    private ulong _lastBasaltVaneAcousticTick = ulong.MaxValue;
    private uint _lastBasaltVaneInspectedRenderId = uint.MaxValue;

    private const float VaneLabelDistSq = 32.0f * 32.0f;
    private const float VaneNearDistSq = 48.0f * 48.0f;
    private const float VaneFarDistSq = 96.0f * 96.0f;

    private struct BasaltVaneLabelKey : IEquatable<BasaltVaneLabelKey>
    {
        public uint VaneId;
        public int State;
        public int GovernorMode;
        public bool Inspected;
        public bool Anchored;
        public int ChimneyTempK;
        public int UpdraftX10;
        public int MassFlowX10;
        public int CowlPct;
        public int SpinX100;
        public int FeatherPct;
        public int BrakePct;
        public int FlywheelKjX10;
        public int WeaveGrade;
        public int LoomRpm;
        public int WeavePct;
        public int WovenMetersX10;
        public uint CompletedBolts;

        public readonly bool Equals(BasaltVaneLabelKey o) =>
            VaneId == o.VaneId && State == o.State && GovernorMode == o.GovernorMode &&
            Inspected == o.Inspected && Anchored == o.Anchored &&
            ChimneyTempK == o.ChimneyTempK && UpdraftX10 == o.UpdraftX10 &&
            MassFlowX10 == o.MassFlowX10 && CowlPct == o.CowlPct &&
            SpinX100 == o.SpinX100 && FeatherPct == o.FeatherPct &&
            BrakePct == o.BrakePct && FlywheelKjX10 == o.FlywheelKjX10 &&
            WeaveGrade == o.WeaveGrade && LoomRpm == o.LoomRpm &&
            WeavePct == o.WeavePct && WovenMetersX10 == o.WovenMetersX10 &&
            CompletedBolts == o.CompletedBolts;
    }

    private struct BasaltVaneRenderCache
    {
        public bool HasRendered;
        public byte LastLodTier;
        public GVector3 RootPos;
        public float RootYaw;
        public float RotorYaw;
        public float RotorScaleXZ;
        public bool BladesPosSet;
        public float BladePitchRad;
        public float LoomPosX;
        public float GradeIdx;
        public bool LabelPosSet;
        public bool HasLabelKey;
        public BasaltVaneLabelKey LabelKey;
    }

    private struct BasaltVanePlumeRenderCache
    {
        public bool HasRendered;
        public GVector3 Origin;
        public GVector3 Scale;
        public float IsSurge;
    }

    private readonly BasaltVaneRenderCache[] _vaneRenderCaches = new BasaltVaneRenderCache[BasaltUpdraftVaneEngine.MaxVanes];
    private readonly BasaltVanePlumeRenderCache[] _vanePlumeCaches = new BasaltVanePlumeRenderCache[BasaltUpdraftVaneEngine.MaxPlumes];

    private static bool VaneVecNear(in GVector3 a, in GVector3 b, float eps = 1e-4f) =>
        MathF.Abs(a.X - b.X) <= eps && MathF.Abs(a.Y - b.Y) <= eps && MathF.Abs(a.Z - b.Z) <= eps;

    public DoubleBufferedSnapshot<BasaltUpdraftVaneSnapshot>? BasaltUpdraftVaneSnapshotBuffer =>
        _basaltUpdraftVaneEngine?.SnapshotBuffer;

    public BasaltUpdraftVaneSnapshot LatestBasaltUpdraftVaneSnapshot =>
        _basaltUpdraftVaneEngine?.SnapshotBuffer.Current ?? _basaltVaneFallbackSnapshot;

    public void InitBasaltUpdraftVanes()
    {
        SVector3 anchorPrime = ResolveProceduralBasaltVaneAnchor(
            _shelterCenterPos.X + 12.5f,
            _shelterCenterPos.Z - 7.5f);
        SVector3 anchorTwin = ResolveProceduralBasaltVaneAnchor(
            _shelterCenterPos.X + 17.5f,
            _shelterCenterPos.Z - 4.5f);

        lock (_basaltVaneLock)
        {
            _basaltUpdraftVaneEngine ??= new BasaltUpdraftVaneEngine();
            _basaltUpdraftVaneEngine.Reset();
            _basaltUpdraftVaneEngine.AttachFluxBus(_causalFluxBus);
            _basaltUpdraftVaneEngine.AttachUnifiedField(_unifiedPotentialField);
            _basaltUpdraftVaneEngine.AttachDfThermodynamics(
                _workOrderDfThermo,
                new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            StampBasaltVaneFoundationVoxels(anchorPrime);
            StampBasaltVaneFoundationVoxels(anchorTwin);

            uint idPrime = _basaltUpdraftVaneEngine.RegisterVane(
                anchorPrime,
                facingYawRad: 0.30f,
                rotorRadiusMeters: 1.40f,
                flywheelMassKg: 420.0f,
                initialChimneyTempK: 560.0f,
                cowlAperture01: 0.88f,
                targetMaxAngularVelRadPerSec: 7.4f,
                weaveGrade: BasaltLoomWeaveGrade.RunethreadBrocade,
                governorMode: BasaltVaneGovernorMode.RunestoneGoverned);

            _basaltUpdraftVaneEngine.RegisterVane(
                anchorTwin,
                facingYawRad: -0.65f,
                rotorRadiusMeters: 1.55f,
                flywheelMassKg: 510.0f,
                initialChimneyTempK: 650.0f,
                cowlAperture01: 0.95f,
                targetMaxAngularVelRadPerSec: 8.2f,
                weaveGrade: BasaltLoomWeaveGrade.GossamerMithril,
                governorMode: BasaltVaneGovernorMode.LoomOverdrive);

            if (idPrime != 0u) _inspectedBasaltVaneId = idPrime;

            _basaltUpdraftVaneEngine.Step(
                0UL,
                _voxelWorld,
                _unifiedPotentialField,
                _workOrderDfThermo,
                _causalFluxBus);
            _basaltUpdraftVaneInitialized = true;
        }
    }

    public void StepBasaltUpdraftVanes(ulong microTick)
    {
        if (!_basaltUpdraftVaneInitialized)
        {
            InitBasaltUpdraftVanes();
        }

        lock (_basaltVaneLock)
        {
            if (_basaltUpdraftVaneEngine == null) return;

            while (_pendingBasaltVaneRequests.TryDequeue(out BasaltUpdraftVaneCommandRequest req))
            {
                ApplyBasaltVaneCommandLocked(req);
            }

            _basaltUpdraftVaneEngine.Step(
                microTick,
                _voxelWorld,
                _unifiedPotentialField,
                _workOrderDfThermo,
                _causalFluxBus);

            if (_lastBasaltVaneHeroCollisionTick != microTick)
            {
                _lastBasaltVaneHeroCollisionTick = microTick;
                lock (_heroInputLock)
                {
                    bool grounded = _heroKinematicBody.IsGrounded;
                    if (_basaltUpdraftVaneEngine.ResolveHeroCollision(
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
    /// Optional direct Hero physics hook for <c>MainWorld.HeroPhysics.cs</c> when stepping
    /// <see cref="AabbVoxelCollider"/> on the presentation thread.
    /// </summary>
    public bool ResolveBasaltUpdraftVaneHeroCollision(ref KinematicBodyState heroBody, ulong microTick = 0UL)
    {
        lock (_basaltVaneLock)
        {
            if (_basaltUpdraftVaneEngine == null) return false;
            _lastBasaltVaneHeroCollisionTick = microTick;
            bool grounded = heroBody.IsGrounded;
            bool changed = _basaltUpdraftVaneEngine.ResolveHeroCollision(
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

    public void RenderBasaltUpdraftVanes()
    {
        BasaltUpdraftVaneSnapshot snap = LatestBasaltUpdraftVaneSnapshot;
        if (!snap.Initialized) return;

        EnsureBasaltVaneVisualRoot();
        if (_basaltVaneRoot == null ||
            _vaneChimneyCowlMesh == null ||
            _vaneRotorHubMesh == null ||
            _vaneSailBladeMesh == null ||
            _vaneFlywheelGovernorMesh == null ||
            _vaneRuneLoomMesh == null ||
            _vaneUpdraftPlumeMesh == null)
        {
            return;
        }

        bool wantRootVisible = !_isPaused && snap.VaneCount > 0;
        if (_basaltVaneRoot.Visible != wantRootVisible)
        {
            _basaltVaneRoot.Visible = wantRootVisible;
        }
        if (!wantRootVisible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * BasaltUpdraftVaneEngine.FixedDeltaTime;
        bool refreshLabels = _lastBasaltVaneLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastBasaltVaneLabelRefreshTick >= 15UL ||
                             _lastBasaltVaneInspectedRenderId != _inspectedBasaltVaneId;
        if (refreshLabels)
        {
            _lastBasaltVaneLabelRefreshTick = tick;
            _lastBasaltVaneInspectedRenderId = _inspectedBasaltVaneId;
        }

        bool injectAcoustics = _volumetricAcoustics != null &&
                               (_lastBasaltVaneAcousticTick == ulong.MaxValue ||
                                tick - _lastBasaltVaneAcousticTick >= 8UL);
        if (injectAcoustics)
        {
            _lastBasaltVaneAcousticTick = tick;
        }

        GVector3 camPos = (_cameraController?.Camera is { } cam && GodotObject.IsInstanceValid(cam) && cam.IsInsideTree())
            ? cam.GlobalPosition
            : (_cameraController?.HeroPosition ?? GVector3.Zero);

        for (int i = 0; i < BasaltUpdraftVaneEngine.MaxVanes; i++)
        {
            bool active = i < snap.VaneCount && snap.Vanes[i].IsActive != 0;
            if (!active)
            {
                if (_vaneNodeRoots[i] != null && _vaneNodeRoots[i]!.Visible)
                {
                    _vaneNodeRoots[i]!.Visible = false;
                }
                _vaneRenderCaches[i].HasRendered = false;
                _vaneRenderCaches[i].HasLabelKey = false;
                continue;
            }

            ref readonly BasaltUpdraftVaneNode v = ref snap.Vanes[i];
            ref BasaltVaneRenderCache cache = ref _vaneRenderCaches[i];

            if (injectAcoustics && v.AcousticPowerWatts > 0.001f && _volumetricAcoustics != null)
            {
                int gx = (int)MathF.Floor(v.Position.X) - (int)_shelterCenterPos.X + (_volumetricAcoustics.DimX / 2);
                int gy = (int)MathF.Floor(v.Position.Y + 1.8f) - (int)_shelterCenterPos.Y + (_volumetricAcoustics.DimY / 2);
                int gz = (int)MathF.Floor(v.Position.Z) - (int)_shelterCenterPos.Z + (_volumetricAcoustics.DimZ / 2);
                if (gx >= 0 && gx < _volumetricAcoustics.DimX &&
                    gy >= 0 && gy < _volumetricAcoustics.DimY &&
                    gz >= 0 && gz < _volumetricAcoustics.DimZ)
                {
                    float impulsePa = Math.Clamp(MathF.Sqrt(v.AcousticPowerWatts) * 3.5f, 0.05f, 12.0f);
                    _volumetricAcoustics.InjectImpulse(gx, gy, gz, impulsePa);
                }
            }

            GVector3 worldPos = new GVector3(v.Position.X, v.Position.Y, v.Position.Z);
            float distSq = worldPos.DistanceSquaredTo(camPos);
            byte lodTier = distSq <= VaneNearDistSq ? (byte)0 : (distSq <= VaneFarDistSq ? (byte)1 : (byte)2);

            bool shouldUpdateVisuals = !cache.HasRendered ||
                                       lodTier != cache.LastLodTier ||
                                       lodTier == 0 ||
                                       (lodTier == 1 && ((tick + (ulong)i) & 7UL) == 0UL) ||
                                       (lodTier == 2 && ((tick + (ulong)i) % 12UL) == 0UL);
            if (!shouldUpdateVisuals)
            {
                continue;
            }

            EnsureBasaltVaneVisual(i);

            Node3D root = _vaneNodeRoots[i]!;
            Node3D rotorPivot = _vaneRotorPivots[i]!;
            MeshInstance3D flywheelMesh = _vaneFlywheelMeshes[i]!;
            MeshInstance3D loomMesh = _vaneLoomMeshes[i]!;
            OmniLight3D hearthLight = _vaneHearthLights[i]!;
            ShaderMaterial chimneyMat = _vaneChimneyMaterials[i]!;
            ShaderMaterial sailMat = _vaneSailMaterials[i]!;
            ShaderMaterial flywheelMat = _vaneFlywheelMaterials[i]!;
            ShaderMaterial loomMat = _vaneLoomMaterials[i]!;
            Label3D label = _vaneLabels[i]!;

            if (!root.Visible) root.Visible = true;
            if (!cache.HasRendered || !VaneVecNear(cache.RootPos, worldPos))
            {
                root.GlobalPosition = worldPos;
                cache.RootPos = worldPos;
            }
            if (!cache.HasRendered || MathF.Abs(cache.RootYaw - v.FacingYawRad) > 1e-4f)
            {
                root.Rotation = new GVector3(0.0f, v.FacingYawRad, 0.0f);
                cache.RootYaw = v.FacingYawRad;
            }

            // Spin vertical-axis rotor & stone flywheel at authoritative Core angle
            float rotorScaleXZ = v.RotorRadiusMeters / BasaltUpdraftVaneEngine.DefaultRotorRadiusMeters;
            if (!cache.HasRendered || MathF.Abs(cache.RotorYaw - v.RotorAngleRad) > 1e-4f)
            {
                GVector3 spinRot = new GVector3(0.0f, v.RotorAngleRad, 0.0f);
                rotorPivot.Rotation = spinRot;
                flywheelMesh.Rotation = spinRot;
                cache.RotorYaw = v.RotorAngleRad;
            }
            if (!cache.HasRendered || MathF.Abs(cache.RotorScaleXZ - rotorScaleXZ) > 1e-4f)
            {
                rotorPivot.Scale = new GVector3(rotorScaleXZ, 1.0f, rotorScaleXZ);
                cache.RotorScaleXZ = rotorScaleXZ;
            }

            // Individually feather each basalt-framed sail blade around its radial arm
            float bladePitchRad = v.FeatherAngle01 * 1.18f;
            if (!cache.BladesPosSet || MathF.Abs(cache.BladePitchRad - bladePitchRad) > 1e-4f)
            {
                for (int b = 0; b < VaneSailBladeCount; b++)
                {
                    MeshInstance3D? blade = _vaneSailBladeMeshes[i, b];
                    if (blade == null) continue;
                    float armAzimuth = b * (MathF.Tau / VaneSailBladeCount);
                    if (!cache.BladesPosSet)
                    {
                        const float armRadius = 1.05f;
                        blade.Position = new GVector3(MathF.Cos(armAzimuth) * armRadius, 2.02f, MathF.Sin(armAzimuth) * armRadius);
                    }
                    blade.Rotation = new GVector3(bladePitchRad, -armAzimuth, 0.0f);
                }
                cache.BladesPosSet = true;
                cache.BladePitchRad = bladePitchRad;
            }

            // Subtle shuttle oscillation on the rune-loom when driven by flywheel shaft
            float shuttleShake = (lodTier < 2 && v.IsWeaving)
                ? 0.025f * MathF.Sin(simTimeSec * MathF.Max(1.0f, v.LoomShuttleCadenceHz) * MathF.Tau)
                : 0.0f;
            float loomX = 1.55f + shuttleShake;
            if (!cache.HasRendered || MathF.Abs(cache.LoomPosX - loomX) > 1e-4f)
            {
                loomMesh.Position = new GVector3(loomX, 0.0f, 0.0f);
                cache.LoomPosX = loomX;
            }

            float heat01 = Math.Clamp(
                (v.ChimneyFloorTempK - BasaltUpdraftVaneEngine.AmbientCavernTempK) / 560.0f,
                0.0f,
                1.0f);
            float updraft01 = Math.Clamp(v.UpdraftVelocityMps / 16.0f, 0.0f, 1.0f);
            float brakeHeat01 = Math.Clamp((v.BrakeShoeHeatK - BasaltUpdraftVaneEngine.AmbientCavernTempK) / 280.0f, 0.0f, 1.0f);
            float weave01 = v.IsWeaving ? Math.Clamp(v.WeaveProgress01, 0.1f, 1.0f) : 0.0f;

            chimneyMat.SetShaderParameter(ApparatusUniforms.Get("u_heat01"), heat01);
            chimneyMat.SetShaderParameter(ApparatusUniforms.Get("u_cowl01"), v.CowlAperture01);
            chimneyMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (v.VaneId * 0.3f));

            sailMat.SetShaderParameter(ApparatusUniforms.Get("u_feather01"), v.FeatherAngle01);
            sailMat.SetShaderParameter(ApparatusUniforms.Get("u_updraft01"), updraft01);
            sailMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (v.VaneId * 0.4f));

            flywheelMat.SetShaderParameter(ApparatusUniforms.Get("u_brake01"), v.GovernorBrakeEngagement01);
            flywheelMat.SetShaderParameter(ApparatusUniforms.Get("u_brake_heat01"), brakeHeat01);
            flywheelMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (v.VaneId * 0.5f));

            float gradeIdx = (float)v.WeaveGrade;
            loomMat.SetShaderParameter(ApparatusUniforms.Get("u_weave01"), weave01);
            if (!cache.HasRendered || MathF.Abs(cache.GradeIdx - gradeIdx) > 1e-4f)
            {
                loomMat.SetShaderParameter(ApparatusUniforms.Get("u_grade_idx"), gradeIdx);
                cache.GradeIdx = gradeIdx;
            }
            loomMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (v.VaneId * 0.6f));

            // Geothermal chimney throat light - culled beyond 96m
            bool wantLight = lodTier < 2 && heat01 > 0.08f;
            if (hearthLight.Visible != wantLight) hearthLight.Visible = wantLight;
            if (wantLight)
            {
                float pulse = 0.92f + (0.08f * MathF.Sin((simTimeSec * 8.5f) + v.VaneId));
                hearthLight.LightColor = new GColor(0.95f, 0.34f, 0.10f).Lerp(new GColor(1.00f, 0.78f, 0.36f), heat01);
                hearthLight.LightEnergy = (0.35f + (1.85f * heat01 * v.CowlAperture01)) * pulse;
            }

            bool nearForLabel = distSq <= VaneLabelDistSq;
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
                BasaltVaneLabelKey nextKey = new()
                {
                    VaneId = v.VaneId,
                    State = (int)v.OperationalState,
                    GovernorMode = (int)v.GovernorMode,
                    Inspected = v.VaneId == _inspectedBasaltVaneId,
                    Anchored = v.IsAnchoredInBasalt != 0,
                    ChimneyTempK = (int)MathF.Round(v.ChimneyFloorTempK),
                    UpdraftX10 = (int)MathF.Round(v.UpdraftVelocityMps * 10.0f),
                    MassFlowX10 = (int)MathF.Round(v.DraftMassFlowKgPerSec * 10.0f),
                    CowlPct = (int)MathF.Round(v.CowlAperture01 * 100.0f),
                    SpinX100 = (int)MathF.Round(v.AngularVelocityRadPerSec * 100.0f),
                    FeatherPct = (int)MathF.Round(v.FeatherAngle01 * 100.0f),
                    BrakePct = (int)MathF.Round(v.GovernorBrakeEngagement01 * 100.0f),
                    FlywheelKjX10 = (int)MathF.Round(v.FlywheelKineticEnergyJ * 0.01f),
                    WeaveGrade = (int)v.WeaveGrade,
                    LoomRpm = (int)MathF.Round(v.LoomShaftRpm),
                    WeavePct = (int)MathF.Round(v.WeaveProgress01 * 100.0f),
                    WovenMetersX10 = (int)MathF.Round(v.TotalBoltMetersWoven * 10.0f),
                    CompletedBolts = v.CompletedBoltsCount
                };
                if (!cache.HasLabelKey || !cache.LabelKey.Equals(nextKey))
                {
                    cache.LabelKey = nextKey;
                    cache.HasLabelKey = true;
                    string inspectTag = nextKey.Inspected ? " [INSPECTED]" : string.Empty;
                    string anchorTag = nextKey.Anchored ? "BASALT-SEATED" : "LOOSE-BED";
                    label.Text =
                        $"BASALT UPDRAFT VANE #{v.VaneId} [{v.OperationalState} | {v.GovernorMode}]{inspectTag}\n" +
                        $"Chimney={v.ChimneyFloorTempK:F0}K | Updraft={v.UpdraftVelocityMps:F1}m/s ({v.DraftMassFlowKgPerSec:F1}kg/s) | Cowl={v.CowlAperture01:P0} | {anchorTag}\n" +
                        $"Spin={v.AngularVelocityRadPerSec:F2}rad/s | Feather={v.FeatherAngle01:P0} | Brake={v.GovernorBrakeEngagement01:P0} | Flywheel={v.FlywheelKineticEnergyJ * 0.001f:F1}kJ\n" +
                        $"RuneLoom={v.WeaveGrade} {v.LoomShaftRpm:F0}RPM ({v.WeaveProgress01:P0}) | Woven={v.TotalBoltMetersWoven:F1}m ({v.CompletedBoltsCount} bolts)";
                }
            }

            cache.HasRendered = true;
            cache.LastLodTier = lodTier;
        }

        // Thermal chimney draft plumes
        for (int p = 0; p < BasaltUpdraftVaneEngine.MaxPlumes; p++)
        {
            bool activePlume = p < snap.PlumeCount && snap.Plumes[p].IsActive != 0;
            if (!activePlume)
            {
                if (_vanePlumeMeshes[p] != null && _vanePlumeMeshes[p]!.Visible)
                {
                    _vanePlumeMeshes[p]!.Visible = false;
                }
                _vanePlumeCaches[p].HasRendered = false;
                continue;
            }

            ref readonly BasaltUpdraftPlumeNode plume = ref snap.Plumes[p];
            GVector3 origin = new GVector3(plume.Origin.X, plume.Origin.Y, plume.Origin.Z);
            float distSq = origin.DistanceSquaredTo(camPos);
            if (distSq > VaneFarDistSq)
            {
                if (_vanePlumeMeshes[p] != null && _vanePlumeMeshes[p]!.Visible)
                {
                    _vanePlumeMeshes[p]!.Visible = false;
                }
                _vanePlumeCaches[p].HasRendered = false;
                continue;
            }

            ref BasaltVanePlumeRenderCache pCache = ref _vanePlumeCaches[p];
            if (distSq > VaneNearDistSq && pCache.HasRendered && ((tick + (ulong)p) & 7UL) != 0UL)
            {
                continue;
            }

            EnsureBasaltPlumeVisual(p);

            MeshInstance3D plumeMesh = _vanePlumeMeshes[p]!;
            ShaderMaterial plumeMat = _vanePlumeMaterials[p]!;
            if (!plumeMesh.Visible) plumeMesh.Visible = true;

            float height = MathF.Max(0.60f, plume.Apex.Y - plume.Origin.Y);
            float radius = MathF.Max(0.35f, plume.RadiusMeters);
            GVector3 scale = new GVector3(radius, height, radius);

            if (!pCache.HasRendered || !VaneVecNear(pCache.Origin, origin))
            {
                plumeMesh.GlobalPosition = origin;
                pCache.Origin = origin;
            }
            if (!pCache.HasRendered || !VaneVecNear(pCache.Scale, scale))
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
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (p * 0.42f));
            pCache.HasRendered = true;
        }
    }

    public string BuildBasaltUpdraftVanesDebugLine()
    {
        BasaltUpdraftVaneSnapshot snap = LatestBasaltUpdraftVaneSnapshot;
        if (!snap.Initialized) return "Basalt Updraft Vanes: Dormant";
        CoreVaneFrame f = snap.Frame;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Basalt Updraft Vanes: {f.ActiveVaneCount} (Spin:{f.SpinningVaneCount} Feather:{f.FeatheredVaneCount} Brake:{f.BrakingVaneCount} Weaving:{f.WeavingLoomCount}) | " +
            $"Draft={f.MeanUpdraftVelocityMps:F1}m/s (Peak {f.PeakUpdraftVelocityMps:F1}m/s) | Shaft={f.TotalShaftPowerWatts:F0}W | " +
            $"Flywheel={f.TotalFlywheelEnergyJ * 0.001f:F1}kJ | Woven={f.TotalBoltMetersWoven:F1}m ({f.TotalCompletedBolts} bolts) [/vane|/updraft]");
    }

    public bool TryHandleBasaltUpdraftVaneCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;

        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/vane" && verb != "vane" && verb != "/updraft" && verb != "updraft") return false;

        return HandleBasaltUpdraftVaneCommand(parts);
    }

    public bool HandleBasaltUpdraftVaneCommand(string[] args)
    {
        if (args == null || args.Length == 0) return false;

        if (!_basaltUpdraftVaneInitialized)
        {
            InitBasaltUpdraftVanes();
        }

        string first = args[0].ToLowerInvariant();
        int offset = (first == "/vane" || first == "vane" || first == "/updraft" || first == "updraft") ? 1 : 0;
        string sub = args.Length > offset ? args[offset].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#a3d8c4]{BuildBasaltUpdraftVanesDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralBasaltVaneAnchor(_cameraController.HeroPosition.X + 3.5f, _cameraController.HeroPosition.Z - 3.5f)
                    : ResolveProceduralBasaltVaneAnchor(_shelterCenterPos.X + 12.5f, _shelterCenterPos.Z - 7.5f);
                float tempK = args.Length > offset + 1 && float.TryParse(args[offset + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedT)
                    ? parsedT
                    : BasaltUpdraftVaneEngine.DefaultChimneyTempK;
                float radius = args.Length > offset + 2 && float.TryParse(args[offset + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedR)
                    ? parsedR
                    : BasaltUpdraftVaneEngine.DefaultRotorRadiusMeters;
                _pendingBasaltVaneRequests.Enqueue(new BasaltUpdraftVaneCommandRequest(
                    BasaltUpdraftVaneCommandKind.Spawn, 0u, p, BasaltVaneGovernorMode.RunestoneGoverned, BasaltLoomWeaveGrade.RunethreadBrocade, tempK, radius, false));
                _commandChat?.AddLogMessage($"[color=#a3d8c4]Queued Basalt Updraft Vane erection (Hearth={tempK:F0}K, Radius={radius:F2}m).[/color]");
                return true;
            }

            case "governor":
            case "mode":
            {
                uint vid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedBasaltVaneId;
                BasaltVaneGovernorMode mode = args.Length > offset + 2 ? ParseVaneGovernorMode(args[offset + 2]) : BasaltVaneGovernorMode.RunestoneGoverned;
                _pendingBasaltVaneRequests.Enqueue(new BasaltUpdraftVaneCommandRequest(
                    BasaltUpdraftVaneCommandKind.SetGovernor, vid, SVector3.Zero, mode, BasaltLoomWeaveGrade.None, 0.0f, 0.0f, false));
                _commandChat?.AddLogMessage($"[color=#a3d8c4]Queued governor mode [{mode}] on basalt vane #{vid}.[/color]");
                return true;
            }

            case "cowl":
            case "aperture":
            {
                uint vid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedBasaltVaneId;
                float ap01 = args.Length > offset + 2 && float.TryParse(args[offset + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedAp)
                    ? parsedAp
                    : 0.85f;
                _pendingBasaltVaneRequests.Enqueue(new BasaltUpdraftVaneCommandRequest(
                    BasaltUpdraftVaneCommandKind.SetAperture, vid, SVector3.Zero, BasaltVaneGovernorMode.RunestoneGoverned, BasaltLoomWeaveGrade.None, ap01, 0.0f, false));
                _commandChat?.AddLogMessage($"[color=#a3d8c4]Queued chimney cowl aperture ({ap01:P0}) on basalt vane #{vid}.[/color]");
                return true;
            }

            case "weave":
            case "loom":
            {
                uint vid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedBasaltVaneId;
                BasaltLoomWeaveGrade grade = args.Length > offset + 2 ? ParseLoomWeaveGrade(args[offset + 2]) : BasaltLoomWeaveGrade.RunethreadBrocade;
                _pendingBasaltVaneRequests.Enqueue(new BasaltUpdraftVaneCommandRequest(
                    BasaltUpdraftVaneCommandKind.SetWeave, vid, SVector3.Zero, BasaltVaneGovernorMode.RunestoneGoverned, grade, 0.0f, 0.0f, false));
                _commandChat?.AddLogMessage($"[color=#a3d8c4]Queued rune-loom weave grade [{grade}] on basalt vane #{vid}.[/color]");
                return true;
            }

            case "stoke":
            case "surge":
            {
                uint vid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedBasaltVaneId;
                float tempK = args.Length > offset + 2 && float.TryParse(args[offset + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedT)
                    ? parsedT
                    : 780.0f;
                _pendingBasaltVaneRequests.Enqueue(new BasaltUpdraftVaneCommandRequest(
                    BasaltUpdraftVaneCommandKind.StokeChimney, vid, SVector3.Zero, BasaltVaneGovernorMode.RunestoneGoverned, BasaltLoomWeaveGrade.None, tempK, 1.0f, false));
                _commandChat?.AddLogMessage($"[color=#ffbc75]Queued geothermal chimney hearth stoke ({tempK:F0}K) on basalt vane #{vid}.[/color]");
                return true;
            }

            case "brake":
            {
                uint vid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedBasaltVaneId;
                bool engage = args.Length <= offset + 2 || !args[offset + 2].Equals("off", StringComparison.OrdinalIgnoreCase);
                _pendingBasaltVaneRequests.Enqueue(new BasaltUpdraftVaneCommandRequest(
                    BasaltUpdraftVaneCommandKind.SetBrake, vid, SVector3.Zero, BasaltVaneGovernorMode.RunestoneGoverned, BasaltLoomWeaveGrade.None, 0.0f, 0.0f, engage));
                _commandChat?.AddLogMessage($"[color=#ffaa44]Queued stone flywheel governor brake ({(engage ? "ENGAGED" : "RELEASED")}) on basalt vane #{vid}.[/color]");
                return true;
            }

            case "speed":
            {
                uint vid = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedBasaltVaneId;
                float maxOmega = args.Length > offset + 2 && float.TryParse(args[offset + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedSpd)
                    ? parsedSpd
                    : BasaltUpdraftVaneEngine.DefaultTargetMaxAngularVelRadPerSec;
                _pendingBasaltVaneRequests.Enqueue(new BasaltUpdraftVaneCommandRequest(
                    BasaltUpdraftVaneCommandKind.SetMaxSpeed, vid, SVector3.Zero, BasaltVaneGovernorMode.RunestoneGoverned, BasaltLoomWeaveGrade.None, maxOmega, 0.0f, false));
                _commandChat?.AddLogMessage($"[color=#a3d8c4]Queued target governor ceiling ({maxOmega:F2}rad/s) on basalt vane #{vid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = args.Length > offset + 1 && uint.TryParse(args[offset + 1], out uint parsedId) ? parsedId : _inspectedBasaltVaneId;
                _inspectedBasaltVaneId = targetId;
                BasaltUpdraftVaneSnapshot snap = LatestBasaltUpdraftVaneSnapshot;
                if (TryFindBasaltVaneInSnapshot(snap, targetId, out BasaltUpdraftVaneNode v))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#a3d8c4]Basalt Updraft Vane #{v.VaneId} [{v.OperationalState} | {v.GovernorMode}] " +
                        $"Chimney={v.ChimneyFloorTempK:F0}K Updraft={v.UpdraftVelocityMps:F1}m/s Cowl={v.CowlAperture01:P0} | " +
                        $"Spin={v.AngularVelocityRadPerSec:F2}rad/s Feather={v.FeatherAngle01:P0} Brake={v.GovernorBrakeEngagement01:P0} Flywheel={v.FlywheelKineticEnergyJ * 0.001f:F1}kJ | " +
                        $"Loom={v.WeaveGrade} {v.LoomShaftRpm:F0}RPM Woven={v.TotalBoltMetersWoven:F1}m ({v.CompletedBoltsCount} bolts)[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Basalt updraft vane #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingBasaltVaneRequests.Enqueue(new BasaltUpdraftVaneCommandRequest(
                    BasaltUpdraftVaneCommandKind.Reset, 0u, SVector3.Zero, BasaltVaneGovernorMode.RunestoneGoverned, BasaltLoomWeaveGrade.None, 0.0f, 0.0f, false));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued basalt updraft vanes reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /vane [status|spawn [temp_k] [radius_m]|governor [id] [free|governed|feather|brake|overdrive]|cowl [id] [0..1]|weave [id] [silk|linen|brocade|sackcloth|mithril|none]|stoke [id] [temp_k]|brake [id] [on|off]|speed [id] [rad_s]|inspect [id]|reset][/color]");
        return true;
    }

    private void ApplyBasaltVaneCommandLocked(BasaltUpdraftVaneCommandRequest req)
    {
        if (_basaltUpdraftVaneEngine == null) return;
        switch (req.Kind)
        {
            case BasaltUpdraftVaneCommandKind.Spawn:
            {
                StampBasaltVaneFoundationVoxels(req.Position);
                uint id = _basaltUpdraftVaneEngine.RegisterVane(
                    req.Position,
                    facingYawRad: 0.0f,
                    rotorRadiusMeters: req.FloatB,
                    flywheelMassKg: BasaltUpdraftVaneEngine.DefaultFlywheelMassKg,
                    initialChimneyTempK: req.FloatA,
                    cowlAperture01: 0.88f,
                    targetMaxAngularVelRadPerSec: BasaltUpdraftVaneEngine.DefaultTargetMaxAngularVelRadPerSec,
                    weaveGrade: req.WeaveGrade,
                    governorMode: req.GovernorMode);
                if (id != 0u) _inspectedBasaltVaneId = id;
                break;
            }
            case BasaltUpdraftVaneCommandKind.SetGovernor:
                _basaltUpdraftVaneEngine.SetGovernorMode(req.VaneId, req.GovernorMode);
                break;
            case BasaltUpdraftVaneCommandKind.SetAperture:
                _basaltUpdraftVaneEngine.SetCowlAperture(req.VaneId, req.FloatA);
                break;
            case BasaltUpdraftVaneCommandKind.SetWeave:
                _basaltUpdraftVaneEngine.SetWeaveGrade(req.VaneId, req.WeaveGrade);
                break;
            case BasaltUpdraftVaneCommandKind.StokeChimney:
                _basaltUpdraftVaneEngine.StokeChimneyHearth(req.VaneId, req.FloatA, req.FloatB);
                break;
            case BasaltUpdraftVaneCommandKind.SetBrake:
                _basaltUpdraftVaneEngine.TriggerManualBrake(req.VaneId, req.FlagA);
                break;
            case BasaltUpdraftVaneCommandKind.SetMaxSpeed:
                _basaltUpdraftVaneEngine.SetTargetAngularSpeed(req.VaneId, req.FloatA);
                break;
            case BasaltUpdraftVaneCommandKind.Reset:
                _basaltUpdraftVaneEngine.Reset();
                break;
        }
    }

    private void StampBasaltVaneFoundationVoxels(SVector3 anchor)
    {
        if (_voxelWorld == null) return;

        int bx = (int)MathF.Floor(anchor.X);
        int by = (int)MathF.Floor(anchor.Y);
        int bz = (int)MathF.Floor(anchor.Z);

        // Basalt chimney plinth collar & sub-hearth thermal stone in VoxelWorld
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                _voxelWorld.SetVoxel(bx + dx, by - 1, bz + dz, CoreVoxel.CreateArchitectural(MaterialId.RockBasalt));
            }
        }
        _voxelWorld.SetVoxel(bx, by - 2, bz, CoreVoxel.CreateSolid(MaterialId.RockBasalt, temperatureK: 580));
        RequestRemesh(RemeshWriter.Construction);
    }

    private SVector3 ResolveProceduralBasaltVaneAnchor(float targetX, float targetZ)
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

    private static bool TryFindBasaltVaneInSnapshot(
        BasaltUpdraftVaneSnapshot snap,
        uint vaneId,
        out BasaltUpdraftVaneNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.VaneCount, snap.Vanes.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Vanes[i].IsActive != 0 && snap.Vanes[i].VaneId == vaneId)
                {
                    found = snap.Vanes[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private static BasaltVaneGovernorMode ParseVaneGovernorMode(string token) => token.ToLowerInvariant() switch
    {
        "free" or "freespin" => BasaltVaneGovernorMode.FreeSpin,
        "feather" or "stall" => BasaltVaneGovernorMode.StallFeathered,
        "brake" or "lock" or "locked" => BasaltVaneGovernorMode.BrakeLocked,
        "overdrive" or "loom" => BasaltVaneGovernorMode.LoomOverdrive,
        _ => BasaltVaneGovernorMode.RunestoneGoverned
    };

    private static BasaltLoomWeaveGrade ParseLoomWeaveGrade(string token) => token.ToLowerInvariant() switch
    {
        "silk" or "cavesilk" => BasaltLoomWeaveGrade.CaveSilk,
        "linen" or "ashen" => BasaltLoomWeaveGrade.AshenLinen,
        "sackcloth" or "sack" => BasaltLoomWeaveGrade.DwarvenSackcloth,
        "mithril" or "gossamer" => BasaltLoomWeaveGrade.GossamerMithril,
        "none" or "off" => BasaltLoomWeaveGrade.None,
        _ => BasaltLoomWeaveGrade.RunethreadBrocade
    };
}
