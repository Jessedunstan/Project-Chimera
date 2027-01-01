using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreSluiceFrame = Chimera.Core.Physics.GlacialBrineSluiceSnapshotFrame;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="GlacialBrineSluiceEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders strict CW-wound
/// procedural <see cref="ArrayMesh"/> dwarven rock-salt &amp; glacier-granite sluice flumes,
/// brine-chilled mithril sluice gates, semi-transparent reflective rime-ice weir crusts
/// (<c>REQ-VIS-04</c>), density-sorted ore-slurry streams, sub-zero spillway ice sheets,
/// and rime-shard breakaway plumes with multi-octave procedural bump-mapped
/// <see cref="ShaderMaterial"/>s (<c>REQ-VIS-02</c>, <c>cull_back</c>, <c>CastShadow = On</c>),
/// displays per-sluice <see cref="Label3D"/> hydraulic &amp; thermal-sink telemetry,
/// exposes an F3 debug line, and handles
/// <c>/brinesluice [status|spawn|gate|open|salinity|ore|feed|breakaway|flush|harvest|inspect|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum BrineSluiceCommandKind : byte
    {
        Spawn = 0,
        SetGateDiscipline = 1,
        SetGateOpening = 2,
        SetSalinity = 3,
        SetOreGrade = 4,
        SetSlurryFeed = 5,
        TriggerBreakaway = 6,
        ApplyFlush = 7,
        HarvestOre = 8,
        Reset = 9
    }

    private readonly record struct BrineSluiceCommandRequest(
        BrineSluiceCommandKind Kind,
        uint SluiceId,
        SVector3 Position,
        GlacialBrineSluiceGateDiscipline GateDiscipline,
        GlacialBrineOreGrade OreGrade,
        float FloatA,
        float FloatB);

    private readonly object _brineSluiceLock = new();
    private GlacialBrineSluiceEngine? _brineSluiceEngine;
    private readonly GlacialBrineSluiceSnapshot _brineSluiceFallbackSnapshot = new();
    private readonly ConcurrentQueue<BrineSluiceCommandRequest> _pendingBrineSluiceRequests = new();
    private bool _brineSluiceInitialized;
    private uint _inspectedBrineSluiceId = 1u;

    private Node3D? _brineSluiceRoot;
    private ArrayMesh? _brineSluiceFlumeMesh;
    private ArrayMesh? _brineSluiceGateMesh;
    private ArrayMesh? _brineSluiceWeirRimeMesh;
    private ArrayMesh? _brineSluiceSlurryMesh;
    private ArrayMesh? _brineSluiceSpillwayIceMesh;
    private ArrayMesh? _brineSluicePlumeMesh;

    private readonly ShaderMaterial?[] _brineSluiceStoneMaterials = new ShaderMaterial?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly ShaderMaterial?[] _brineSluiceGateMaterials = new ShaderMaterial?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly ShaderMaterial?[] _brineSluiceRimeMaterials = new ShaderMaterial?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly ShaderMaterial?[] _brineSluiceSlurryMaterials = new ShaderMaterial?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly ShaderMaterial?[] _brineSluiceSpillIceMaterials = new ShaderMaterial?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly ShaderMaterial?[] _brineSluicePlumeMaterials = new ShaderMaterial?[GlacialBrineSluiceEngine.MaxPlumes];

    private readonly Node3D?[] _brineSluiceNodeRoots = new Node3D?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly MeshInstance3D?[] _brineSluiceFlumeMeshes = new MeshInstance3D?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly MeshInstance3D?[] _brineSluiceGateMeshes = new MeshInstance3D?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly MeshInstance3D?[] _brineSluiceWeirRimeMeshes = new MeshInstance3D?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly MeshInstance3D?[] _brineSluiceSlurryMeshes = new MeshInstance3D?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly MeshInstance3D?[] _brineSluiceSpillIceMeshes = new MeshInstance3D?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly Label3D?[] _brineSluiceLabels = new Label3D?[GlacialBrineSluiceEngine.MaxSluices];
    private readonly MeshInstance3D?[] _brineSluicePlumeMeshes = new MeshInstance3D?[GlacialBrineSluiceEngine.MaxPlumes];

    private ulong _lastBrineSluiceLabelRefreshTick = ulong.MaxValue;
    private uint _lastBrineSluiceInspectedRenderId = uint.MaxValue;

    private const float SluiceLabelDistSq = 32.0f * 32.0f;
    private const float SluiceNearDistSq = 48.0f * 48.0f;
    private const float SluiceFarDistSq = 96.0f * 96.0f;

    private struct GlacialBrineSluiceLabelKey : IEquatable<GlacialBrineSluiceLabelKey>
    {
        public uint SluiceId;
        public int Status;
        public int Discipline;
        public bool Inspected;
        public int GatePct;
        public int FrostPct;
        public int BrineTempCx10;
        public int FreezeCx10;
        public int SaltPct;
        public int FlowX10;
        public int JetVelX10;
        public int WeirRimePct;
        public int JamPct;
        public int SpillIcePct;
        public int OreGrade;
        public int OreRecX100;
        public int TrapPct;
        public int SinkW;
        public int HeatKjX10;
        public int ShearKgX10;

        public readonly bool Equals(GlacialBrineSluiceLabelKey o) =>
            SluiceId == o.SluiceId && Status == o.Status && Discipline == o.Discipline &&
            Inspected == o.Inspected && GatePct == o.GatePct && FrostPct == o.FrostPct &&
            BrineTempCx10 == o.BrineTempCx10 && FreezeCx10 == o.FreezeCx10 && SaltPct == o.SaltPct &&
            FlowX10 == o.FlowX10 && JetVelX10 == o.JetVelX10 && WeirRimePct == o.WeirRimePct &&
            JamPct == o.JamPct && SpillIcePct == o.SpillIcePct && OreGrade == o.OreGrade &&
            OreRecX100 == o.OreRecX100 && TrapPct == o.TrapPct && SinkW == o.SinkW &&
            HeatKjX10 == o.HeatKjX10 && ShearKgX10 == o.ShearKgX10;
    }

    private struct GlacialBrineSluiceRenderCache
    {
        public bool HasRendered;
        public byte LastLodTier;
        public GVector3 RootPos;
        public float RootYaw;
        public GVector3 FlumeScale;
        public GVector3 GatePos;
        public GVector3 GateScale;
        public GVector3 WeirPos;
        public GVector3 WeirScale;
        public GVector3 SlurryPos;
        public GVector3 SlurryScale;
        public GVector3 SpillPos;
        public GVector3 SpillScale;
        public float OreGradeFloat;
        public bool LabelPosSet;
        public bool HasLabelKey;
        public GlacialBrineSluiceLabelKey LabelKey;
    }

    private struct GlacialBrinePlumeRenderCache
    {
        public bool HasRendered;
        public GVector3 Origin;
        public float Yaw;
        public GVector3 Scale;
    }

    private readonly GlacialBrineSluiceRenderCache[] _brineSluiceRenderCaches = new GlacialBrineSluiceRenderCache[GlacialBrineSluiceEngine.MaxSluices];
    private readonly GlacialBrinePlumeRenderCache[] _brineSluicePlumeCaches = new GlacialBrinePlumeRenderCache[GlacialBrineSluiceEngine.MaxPlumes];

    private static bool SluiceVecNear(in GVector3 a, in GVector3 b, float eps = 1e-4f) =>
        MathF.Abs(a.X - b.X) <= eps && MathF.Abs(a.Y - b.Y) <= eps && MathF.Abs(a.Z - b.Z) <= eps;

    public DoubleBufferedSnapshot<GlacialBrineSluiceSnapshot>? GlacialBrineSluiceSnapshotBuffer =>
        _brineSluiceEngine?.SnapshotBuffer;

    public GlacialBrineSluiceSnapshot LatestGlacialBrineSluiceSnapshot =>
        _brineSluiceEngine?.SnapshotBuffer.Current ?? _brineSluiceFallbackSnapshot;

    public void InitGlacialBrineSluices()
    {
        SVector3 anchorMithrilSluice = ResolveProceduralBrineSluiceAnchor(
            _shelterCenterPos.X - 13.5f,
            _shelterCenterPos.Z + 9.0f);
        SVector3 anchorGalenaSluice = ResolveProceduralBrineSluiceAnchor(
            _shelterCenterPos.X - 17.5f,
            _shelterCenterPos.Z + 5.5f);

        SeedGlacialBrineSluiceVoxels(anchorMithrilSluice);
        SeedGlacialBrineSluiceVoxels(anchorGalenaSluice);

        lock (_brineSluiceLock)
        {
            _brineSluiceEngine ??= new GlacialBrineSluiceEngine();
            _brineSluiceEngine.Reset();
            _brineSluiceEngine.AttachFluxBus(_causalFluxBus);
            _brineSluiceEngine.AttachUnifiedField(_unifiedPotentialField);
            _brineSluiceEngine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            uint idMithril = _brineSluiceEngine.RegisterSluice(
                anchorMithrilSluice,
                facingYawRad: 0.30f,
                channelLengthMeters: 7.4f,
                channelWidthMeters: 1.20f,
                sluiceSlopeRad: 0.14f,
                salinityMassFrac01: 0.21f,
                initialBrineTempK: 262.15f,
                oreGrade: GlacialBrineOreGrade.MithrilWash,
                gateDiscipline: GlacialBrineSluiceGateDiscipline.FullFlume,
                initialWeirRime01: 0.20f);

            _brineSluiceEngine.RegisterSluice(
                anchorGalenaSluice,
                facingYawRad: -0.45f,
                channelLengthMeters: 6.8f,
                channelWidthMeters: 1.05f,
                sluiceSlopeRad: 0.16f,
                salinityMassFrac01: 0.17f,
                initialBrineTempK: 260.45f,
                oreGrade: GlacialBrineOreGrade.SilverGalena,
                gateDiscipline: GlacialBrineSluiceGateDiscipline.ThrottledWeir,
                initialWeirRime01: 0.36f);

            if (idMithril != 0u) _inspectedBrineSluiceId = idMithril;

            _brineSluiceEngine.Step(
                0UL,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _unifiedPotentialField,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);
            _brineSluiceInitialized = true;
        }
    }

    public void StepGlacialBrineSluices(ulong tick)
    {
        if (!_brineSluiceInitialized)
        {
            InitGlacialBrineSluices();
        }

        lock (_brineSluiceLock)
        {
            if (_brineSluiceEngine == null) return;

            _brineSluiceEngine.AttachFluxBus(_causalFluxBus);
            _brineSluiceEngine.AttachUnifiedField(_unifiedPotentialField);
            _brineSluiceEngine.AttachHydrology(
                _pressurizedHydrologyEngine,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);

            while (_pendingBrineSluiceRequests.TryDequeue(out BrineSluiceCommandRequest req))
            {
                ApplyBrineSluiceCommandLocked(req);
            }

            _brineSluiceEngine.UpdateSimulation(
                tick,
                GlacialBrineSluiceEngine.FixedDeltaTime,
                _voxelWorld,
                _pressurizedHydrologyEngine,
                _unifiedPotentialField,
                _causalFluxBus,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);
        }
    }

    public void RenderGlacialBrineSluices()
    {
        GlacialBrineSluiceSnapshot snap = LatestGlacialBrineSluiceSnapshot;
        if (!snap.Initialized) return;

        EnsureBrineSluiceVisualRoot();
        if (_brineSluiceRoot == null ||
            _brineSluiceFlumeMesh == null ||
            _brineSluiceGateMesh == null ||
            _brineSluiceWeirRimeMesh == null ||
            _brineSluiceSlurryMesh == null ||
            _brineSluiceSpillwayIceMesh == null ||
            _brineSluicePlumeMesh == null)
        {
            return;
        }

        bool wantRootVisible = !_isPaused && snap.SluiceCount > 0;
        if (_brineSluiceRoot.Visible != wantRootVisible)
        {
            _brineSluiceRoot.Visible = wantRootVisible;
        }
        if (!wantRootVisible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * GlacialBrineSluiceEngine.FixedDeltaTime;
        bool refreshLabels = _lastBrineSluiceLabelRefreshTick == ulong.MaxValue ||
                             tick - _lastBrineSluiceLabelRefreshTick >= 15UL ||
                             _lastBrineSluiceInspectedRenderId != _inspectedBrineSluiceId;
        if (refreshLabels)
        {
            _lastBrineSluiceLabelRefreshTick = tick;
            _lastBrineSluiceInspectedRenderId = _inspectedBrineSluiceId;
        }

        GVector3 camPos = (_cameraController?.Camera is { } cam && GodotObject.IsInstanceValid(cam) && cam.IsInsideTree())
            ? cam.GlobalPosition
            : (_cameraController?.HeroPosition ?? GVector3.Zero);

        for (int i = 0; i < GlacialBrineSluiceEngine.MaxSluices; i++)
        {
            bool active = i < snap.SluiceCount && snap.Sluices[i].IsActive != 0;
            if (!active)
            {
                if (_brineSluiceNodeRoots[i] != null && _brineSluiceNodeRoots[i]!.Visible)
                {
                    _brineSluiceNodeRoots[i]!.Visible = false;
                }
                _brineSluiceRenderCaches[i].HasRendered = false;
                _brineSluiceRenderCaches[i].HasLabelKey = false;
                continue;
            }

            ref readonly GlacialBrineSluiceNode sluice = ref snap.Sluices[i];
            ref GlacialBrineSluiceRenderCache cache = ref _brineSluiceRenderCaches[i];

            GVector3 worldPos = new GVector3(sluice.Position.X, sluice.Position.Y, sluice.Position.Z);
            float distSq = worldPos.DistanceSquaredTo(camPos);
            byte lodTier = distSq <= SluiceNearDistSq ? (byte)0 : (distSq <= SluiceFarDistSq ? (byte)1 : (byte)2);

            bool shouldUpdateVisuals = !cache.HasRendered ||
                                       lodTier != cache.LastLodTier ||
                                       lodTier == 0 ||
                                       (lodTier == 1 && ((tick + (ulong)i) & 7UL) == 0UL) ||
                                       (lodTier == 2 && ((tick + (ulong)i) % 12UL) == 0UL);
            if (!shouldUpdateVisuals)
            {
                continue;
            }

            EnsureBrineSluiceVisual(i);

            Node3D root = _brineSluiceNodeRoots[i]!;
            MeshInstance3D flumeMesh = _brineSluiceFlumeMeshes[i]!;
            MeshInstance3D gateMesh = _brineSluiceGateMeshes[i]!;
            MeshInstance3D weirRimeMesh = _brineSluiceWeirRimeMeshes[i]!;
            MeshInstance3D slurryMesh = _brineSluiceSlurryMeshes[i]!;
            MeshInstance3D spillIceMesh = _brineSluiceSpillIceMeshes[i]!;
            ShaderMaterial stoneMat = _brineSluiceStoneMaterials[i]!;
            ShaderMaterial gateMat = _brineSluiceGateMaterials[i]!;
            ShaderMaterial rimeMat = _brineSluiceRimeMaterials[i]!;
            ShaderMaterial slurryMat = _brineSluiceSlurryMaterials[i]!;
            ShaderMaterial spillIceMat = _brineSluiceSpillIceMaterials[i]!;
            Label3D label = _brineSluiceLabels[i]!;

            float lenScale = sluice.ChannelLengthMeters / GlacialBrineSluiceEngine.DefaultChannelLengthMeters;
            float widScale = sluice.ChannelWidthMeters / GlacialBrineSluiceEngine.DefaultChannelWidthMeters;

            if (!root.Visible) root.Visible = true;
            if (!cache.HasRendered || !SluiceVecNear(cache.RootPos, worldPos))
            {
                root.GlobalPosition = worldPos;
                cache.RootPos = worldPos;
            }
            if (!cache.HasRendered || MathF.Abs(cache.RootYaw - sluice.FacingYawRad) > 1e-4f)
            {
                root.Rotation = new GVector3(0.0f, sluice.FacingYawRad, 0.0f);
                cache.RootYaw = sluice.FacingYawRad;
            }

            GVector3 flumeScale = new GVector3(widScale, 1.0f, lenScale);
            if (!cache.HasRendered || !SluiceVecNear(cache.FlumeScale, flumeScale))
            {
                flumeMesh.Scale = flumeScale;
                cache.FlumeScale = flumeScale;
            }

            // Brine-chilled sluice gate leaf lifts vertically inside the stone gate stanchions
            float gateLiftY = 0.24f + (sluice.GateOpening01 * 0.88f);
            GVector3 gatePos = new GVector3(0.0f, gateLiftY, 0.42f * lenScale);
            GVector3 gateScale = new GVector3(widScale, 1.0f, 1.0f);
            if (!cache.HasRendered || !SluiceVecNear(cache.GatePos, gatePos))
            {
                gateMesh.Position = gatePos;
                cache.GatePos = gatePos;
            }
            if (!cache.HasRendered || !SluiceVecNear(cache.GateScale, gateScale))
            {
                gateMesh.Scale = gateScale;
                cache.GateScale = gateScale;
            }

            // Rime-ice weir crust grows across the weir throat and shudders during shear breakaway
            float dropAtWeir = MathF.Sin(sluice.SluiceSlopeRad) * (sluice.ChannelLengthMeters * 0.68f);
            float shearJitter = (lodTier < 2 && sluice.ShearBreakawayActive != 0)
                ? MathF.Sin(simTimeSec * 48.0f + i) * 0.05f * sluice.ShearBreakawayPulse01
                : 0.0f;
            float rimeScaleY = 0.12f + (sluice.WeirRimeThickness01 * 1.45f);
            bool wantWeir = sluice.WeirRimeThickness01 > 0.03f || sluice.ShearBreakawayActive != 0;
            if (weirRimeMesh.Visible != wantWeir) weirRimeMesh.Visible = wantWeir;
            if (wantWeir)
            {
                GVector3 weirPos = new GVector3(shearJitter, -dropAtWeir + 0.26f, 0.68f * sluice.ChannelLengthMeters);
                GVector3 weirScale = new GVector3(widScale * (0.65f + 0.45f * sluice.WeirRimeThickness01), rimeScaleY, 1.0f + sluice.WeirFreezeJam01 * 0.65f);
                if (!cache.HasRendered || !SluiceVecNear(cache.WeirPos, weirPos))
                {
                    weirRimeMesh.Position = weirPos;
                    cache.WeirPos = weirPos;
                }
                if (!cache.HasRendered || !SluiceVecNear(cache.WeirScale, weirScale))
                {
                    weirRimeMesh.Scale = weirScale;
                    cache.WeirScale = weirScale;
                }
            }

            // Density-sorted ore-slurry stream ribbons down the sloped riffled bed
            float flow01 = Math.Clamp(sluice.SluiceFlowLps / 42.0f, 0.0f, 1.0f);
            bool wantSlurry = flow01 > 0.015f;
            if (slurryMesh.Visible != wantSlurry) slurryMesh.Visible = wantSlurry;
            if (wantSlurry)
            {
                GVector3 slurryPos = new GVector3(0.0f, 0.22f + (0.14f * sluice.HeadWaterDepth01), 0.35f);
                GVector3 slurryScale = new GVector3(widScale * 0.94f, 0.55f + (0.75f * sluice.HeadWaterDepth01), lenScale * 0.95f);
                if (!cache.HasRendered || !SluiceVecNear(cache.SlurryPos, slurryPos))
                {
                    slurryMesh.Position = slurryPos;
                    cache.SlurryPos = slurryPos;
                }
                if (!cache.HasRendered || !SluiceVecNear(cache.SlurryScale, slurryScale))
                {
                    slurryMesh.Scale = slurryScale;
                    cache.SlurryScale = slurryScale;
                }
            }

            // Sub-zero brine spillway ice sheet freezes across the flared tail apron
            float dropLip = MathF.Sin(sluice.SluiceSlopeRad) * sluice.ChannelLengthMeters;
            bool wantSpillIce = sluice.SpillwayIceSheet01 > 0.04f;
            if (spillIceMesh.Visible != wantSpillIce) spillIceMesh.Visible = wantSpillIce;
            if (wantSpillIce)
            {
                GVector3 spillPos = new GVector3(0.0f, -dropLip + 0.12f, sluice.ChannelLengthMeters * 0.88f);
                GVector3 spillScale = new GVector3(widScale * 1.06f, 0.15f + (sluice.SpillwayIceSheet01 * 1.35f), lenScale * 0.42f);
                if (!cache.HasRendered || !SluiceVecNear(cache.SpillPos, spillPos))
                {
                    spillIceMesh.Position = spillPos;
                    cache.SpillPos = spillPos;
                }
                if (!cache.HasRendered || !SluiceVecNear(cache.SpillScale, spillScale))
                {
                    spillIceMesh.Scale = spillScale;
                    cache.SpillScale = spillScale;
                }
            }

            float frostChill01 = Math.Clamp((GlacialBrineSluiceEngine.FreshWaterFreezeTempK - sluice.BrineTempK) / 18.0f, 0.0f, 1.0f);
            float salinity01 = Math.Clamp(sluice.SalinityMassFrac01 / GlacialBrineSluiceEngine.MaxSalinityMassFrac01, 0.0f, 1.0f);

            stoneMat.SetShaderParameter(ApparatusUniforms.Get("u_frost_chill01"), frostChill01);
            stoneMat.SetShaderParameter(ApparatusUniforms.Get("u_wetness01"), Math.Clamp(sluice.HeadWaterDepth01, 0.0f, 1.0f));
            stoneMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (sluice.SluiceId * 0.3f));

            gateMat.SetShaderParameter(ApparatusUniforms.Get("u_gate_frost01"), sluice.GateSealFrost01);
            gateMat.SetShaderParameter(ApparatusUniforms.Get("u_gate_open01"), sluice.GateOpening01);
            gateMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            rimeMat.SetShaderParameter(ApparatusUniforms.Get("u_rime01"), sluice.WeirRimeThickness01);
            rimeMat.SetShaderParameter(ApparatusUniforms.Get("u_shear_pulse01"), sluice.ShearBreakawayPulse01);
            rimeMat.SetShaderParameter(ApparatusUniforms.Get("u_salinity01"), salinity01);
            rimeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (i * 0.4f));

            float oreGradeF = (float)sluice.OreGrade;
            slurryMat.SetShaderParameter(ApparatusUniforms.Get("u_flow01"), flow01);
            slurryMat.SetShaderParameter(ApparatusUniforms.Get("u_slurry_load01"), sluice.BedSlurryLoad01);
            if (!cache.HasRendered || MathF.Abs(cache.OreGradeFloat - oreGradeF) > 1e-4f)
            {
                slurryMat.SetShaderParameter(ApparatusUniforms.Get("u_ore_grade"), oreGradeF);
                cache.OreGradeFloat = oreGradeF;
            }
            slurryMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (i * 0.25f));

            spillIceMat.SetShaderParameter(ApparatusUniforms.Get("u_rime01"), sluice.SpillwayIceSheet01);
            spillIceMat.SetShaderParameter(ApparatusUniforms.Get("u_shear_pulse01"), sluice.ShearBreakawayPulse01);
            spillIceMat.SetShaderParameter(ApparatusUniforms.Get("u_salinity01"), salinity01);
            spillIceMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + 1.1f);

            bool nearForLabel = distSq <= SluiceLabelDistSq;
            if (label.Visible != nearForLabel)
            {
                label.Visible = nearForLabel;
            }
            if (nearForLabel && (refreshLabels || !cache.HasLabelKey))
            {
                if (!cache.LabelPosSet)
                {
                    label.Position = new GVector3(0.0f, 2.75f, sluice.ChannelLengthMeters * 0.50f);
                    cache.LabelPosSet = true;
                }
                GlacialBrineSluiceLabelKey nextKey = new()
                {
                    SluiceId = sluice.SluiceId,
                    Status = (int)sluice.Status,
                    Discipline = (int)sluice.GateDiscipline,
                    Inspected = sluice.SluiceId == _inspectedBrineSluiceId,
                    GatePct = (int)MathF.Round(sluice.GateOpening01 * 100.0f),
                    FrostPct = (int)MathF.Round(sluice.GateSealFrost01 * 100.0f),
                    BrineTempCx10 = (int)MathF.Round(sluice.BrineTempC * 10.0f),
                    FreezeCx10 = (int)MathF.Round(sluice.BrineFreezePointC * 10.0f),
                    SaltPct = (int)MathF.Round(sluice.SalinityMassFrac01 * 100.0f),
                    FlowX10 = (int)MathF.Round(sluice.SluiceFlowLps * 10.0f),
                    JetVelX10 = (int)MathF.Round(sluice.JetVelocityMps * 10.0f),
                    WeirRimePct = (int)MathF.Round(sluice.WeirRimeThickness01 * 100.0f),
                    JamPct = (int)MathF.Round(sluice.WeirFreezeJam01 * 100.0f),
                    SpillIcePct = (int)MathF.Round(sluice.SpillwayIceSheet01 * 100.0f),
                    OreGrade = (int)sluice.OreGrade,
                    OreRecX100 = (int)MathF.Round(sluice.HeavyOreRecoveredKg * 100.0f),
                    TrapPct = (int)MathF.Round(sluice.RiffleTrapEfficiency01 * 100.0f),
                    SinkW = (int)MathF.Round(sluice.FrostChillSinkWatts),
                    HeatKjX10 = (int)MathF.Round(sluice.HeatExtractedKj * 10.0f),
                    ShearKgX10 = (int)MathF.Round(sluice.TotalRimeShearedKg * 10.0f)
                };
                if (!cache.HasLabelKey || !cache.LabelKey.Equals(nextKey))
                {
                    cache.LabelKey = nextKey;
                    cache.HasLabelKey = true;
                    string inspectTag = nextKey.Inspected ? " [INSPECTED]" : string.Empty;
                    label.Text =
                        $"GLACIAL BRINE SLUICE #{sluice.SluiceId} [{sluice.Status} | {sluice.GateDiscipline}]{inspectTag}\n" +
                        $"Gate={sluice.GateOpening01:P0} (Frost {sluice.GateSealFrost01:P0}) | Brine={sluice.BrineTempC:F1}C (Freeze {sluice.BrineFreezePointC:F1}C, Salt {sluice.SalinityMassFrac01:P0})\n" +
                        $"Flow={sluice.SluiceFlowLps:F1}L/s ({sluice.JetVelocityMps:F1}m/s) | WeirRime={sluice.WeirRimeThickness01:P0} (Jam {sluice.WeirFreezeJam01:P0}) | SpillIce={sluice.SpillwayIceSheet01:P0}\n" +
                        $"Ore [{sluice.OreGrade}] Rec={sluice.HeavyOreRecoveredKg:F2}kg (Trap {sluice.RiffleTrapEfficiency01:P0}) | Sink={sluice.FrostChillSinkWatts:F0}W ({sluice.HeatExtractedKj:F1}kJ) | Shear={sluice.TotalRimeShearedKg:F1}kg";
                }
            }

            cache.HasRendered = true;
            cache.LastLodTier = lodTier;
        }

        for (int p = 0; p < GlacialBrineSluiceEngine.MaxPlumes; p++)
        {
            bool activePlume = p < snap.PlumeCount && snap.Plumes[p].IsActive != 0;
            if (!activePlume)
            {
                if (_brineSluicePlumeMeshes[p] != null && _brineSluicePlumeMeshes[p]!.Visible)
                {
                    _brineSluicePlumeMeshes[p]!.Visible = false;
                }
                _brineSluicePlumeCaches[p].HasRendered = false;
                continue;
            }

            ref readonly GlacialBrineSpillwayPlume plume = ref snap.Plumes[p];
            GVector3 origin = new(plume.SpillwayLipPos.X, plume.SpillwayLipPos.Y, plume.SpillwayLipPos.Z);
            float distSq = origin.DistanceSquaredTo(camPos);
            if (distSq > SluiceFarDistSq)
            {
                if (_brineSluicePlumeMeshes[p] != null && _brineSluicePlumeMeshes[p]!.Visible)
                {
                    _brineSluicePlumeMeshes[p]!.Visible = false;
                }
                _brineSluicePlumeCaches[p].HasRendered = false;
                continue;
            }

            ref GlacialBrinePlumeRenderCache pCache = ref _brineSluicePlumeCaches[p];
            if (distSq > SluiceNearDistSq && pCache.HasRendered && ((tick + (ulong)p) & 7UL) != 0UL)
            {
                continue;
            }

            EnsureBrineSluicePlumeVisual(p);

            MeshInstance3D plumeMesh = _brineSluicePlumeMeshes[p]!;
            ShaderMaterial plumeMat = _brineSluicePlumeMaterials[p]!;
            if (!plumeMesh.Visible) plumeMesh.Visible = true;

            GVector3 impact = new(plume.PlumeImpactPos.X, plume.PlumeImpactPos.Y, plume.PlumeImpactPos.Z);
            GVector3 span = impact - origin;
            float horizDist = MathF.Sqrt((span.X * span.X) + (span.Z * span.Z));
            float yaw = MathF.Atan2(span.X, span.Z);
            GVector3 scale = new GVector3(
                MathF.Max(0.32f, plume.StreamWidthMeters),
                MathF.Max(0.55f, MathF.Abs(span.Y)),
                MathF.Max(0.55f, horizDist));

            if (!pCache.HasRendered || !SluiceVecNear(pCache.Origin, origin))
            {
                plumeMesh.GlobalPosition = origin;
                pCache.Origin = origin;
            }
            if (!pCache.HasRendered || MathF.Abs(pCache.Yaw - yaw) > 1e-4f)
            {
                plumeMesh.Rotation = new GVector3(0.0f, yaw, 0.0f);
                pCache.Yaw = yaw;
            }
            if (!pCache.HasRendered || !SluiceVecNear(pCache.Scale, scale))
            {
                plumeMesh.Scale = scale;
                pCache.Scale = scale;
            }

            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_flow01"), Math.Clamp(plume.SpillwayFlowLps / 45.0f, 0.0f, 1.0f));
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_turbidity01"), plume.SlurryTurbidity01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_shard_burst01"), plume.RimeShardBurst01);
            plumeMat.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec + (p * 0.35f));
            pCache.HasRendered = true;
        }
    }

    public string BuildGlacialBrineSluicesDebugLine()
    {
        GlacialBrineSluiceSnapshot snap = LatestGlacialBrineSluiceSnapshot;
        if (!snap.Initialized) return "Glacial Brine Sluices: Dormant";
        CoreSluiceFrame f = snap.Frame;
        float meanC = SimulationConstants.KelvinToCelsius(f.MeanBrineTempK);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Glacial Brine Sluices: {f.ActiveSluiceCount} (Flow:{f.FlowingCount} WeirJam:{f.WeirJammedCount} SpillFreeze:{f.SpillwayFrozenCount} Breakaway:{f.ShearBreakawayCount}) | " +
            $"Brine={meanC:F1}C | WeirRime={f.MeanWeirRime01:P0} | SpillIce={f.MeanSpillwayIce01:P0} | " +
            $"Flow={f.TotalSluiceFlowLps:F1}L/s | Ore={f.TotalHeavyOreRecoveredKg:F2}kg | Sink={f.TotalFrostChillSinkWatts:F0}W | Sheared={f.TotalRimeShearedKg:F1}kg [/brinesluice]");
    }

    public bool TryHandleGlacialBrineSluiceCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;
        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/brinesluice" && verb != "brinesluice") return false;

        return HandleGlacialBrineSluiceCommandParts(parts);
    }

    public bool HandleGlacialBrineSluiceCommandParts(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#9be4ff]{BuildGlacialBrineSluicesDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralBrineSluiceAnchor(_cameraController.HeroPosition.X + 3.2f, _cameraController.HeroPosition.Z + 3.2f)
                    : ResolveProceduralBrineSluiceAnchor(_shelterCenterPos.X - 13.5f, _shelterCenterPos.Z + 9.0f);
                GlacialBrineOreGrade grade = parts.Length >= 3 ? ParseOreGrade(parts[2]) : GlacialBrineOreGrade.MithrilWash;
                float salinity = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedSalt)
                    ? parsedSalt
                    : GlacialBrineSluiceEngine.DefaultSalinityMassFrac01;
                _pendingBrineSluiceRequests.Enqueue(new BrineSluiceCommandRequest(
                    BrineSluiceCommandKind.Spawn,
                    0u,
                    p,
                    GlacialBrineSluiceGateDiscipline.FullFlume,
                    grade,
                    salinity,
                    262.15f));
                _commandChat?.AddLogMessage($"[color=#9be4ff]Queued glacial brine sluice construction ({grade}, salinity={salinity:P0}).[/color]");
                return true;
            }

            case "gate":
            {
                uint sid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBrineSluiceId;
                GlacialBrineSluiceGateDiscipline disc = parts.Length >= 4
                    ? ParseGateDiscipline(parts[3])
                    : GlacialBrineSluiceGateDiscipline.FullFlume;
                _pendingBrineSluiceRequests.Enqueue(new BrineSluiceCommandRequest(
                    BrineSluiceCommandKind.SetGateDiscipline, sid, SVector3.Zero, disc, GlacialBrineOreGrade.MithrilWash, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#9be4ff]Queued sluice gate discipline {disc} on brine sluice #{sid}.[/color]");
                return true;
            }

            case "open":
            {
                uint sid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBrineSluiceId;
                float opening = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedOpen)
                    ? parsedOpen
                    : 0.85f;
                _pendingBrineSluiceRequests.Enqueue(new BrineSluiceCommandRequest(
                    BrineSluiceCommandKind.SetGateOpening, sid, SVector3.Zero, GlacialBrineSluiceGateDiscipline.FullFlume, GlacialBrineOreGrade.MithrilWash, opening, 0.0f));
                _commandChat?.AddLogMessage($"[color=#9be4ff]Queued sluice gate opening ({opening:P0}) on brine sluice #{sid}.[/color]");
                return true;
            }

            case "salinity":
            {
                uint sid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBrineSluiceId;
                float salt = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedSalt)
                    ? parsedSalt
                    : 0.22f;
                _pendingBrineSluiceRequests.Enqueue(new BrineSluiceCommandRequest(
                    BrineSluiceCommandKind.SetSalinity, sid, SVector3.Zero, GlacialBrineSluiceGateDiscipline.FullFlume, GlacialBrineOreGrade.MithrilWash, salt, 0.0f));
                _commandChat?.AddLogMessage($"[color=#b8f2ff]Queued brine salinity ({salt:P0}) on brine sluice #{sid}.[/color]");
                return true;
            }

            case "ore":
            {
                uint sid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBrineSluiceId;
                GlacialBrineOreGrade grade = parts.Length >= 4 ? ParseOreGrade(parts[3]) : GlacialBrineOreGrade.MithrilWash;
                _pendingBrineSluiceRequests.Enqueue(new BrineSluiceCommandRequest(
                    BrineSluiceCommandKind.SetOreGrade, sid, SVector3.Zero, GlacialBrineSluiceGateDiscipline.FullFlume, grade, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#d8e8ff]Queued ore-slurry charge ({grade}) on brine sluice #{sid}.[/color]");
                return true;
            }

            case "feed":
            {
                uint sid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBrineSluiceId;
                float rate = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedRate)
                    ? parsedRate
                    : 4.5f;
                _pendingBrineSluiceRequests.Enqueue(new BrineSluiceCommandRequest(
                    BrineSluiceCommandKind.SetSlurryFeed, sid, SVector3.Zero, GlacialBrineSluiceGateDiscipline.FullFlume, GlacialBrineOreGrade.MithrilWash, rate, 0.0f));
                _commandChat?.AddLogMessage($"[color=#d8e8ff]Queued ore-slurry feed rate ({rate:F2} kg/s) on brine sluice #{sid}.[/color]");
                return true;
            }

            case "breakaway":
            {
                uint sid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBrineSluiceId;
                _pendingBrineSluiceRequests.Enqueue(new BrineSluiceCommandRequest(
                    BrineSluiceCommandKind.TriggerBreakaway, sid, SVector3.Zero, GlacialBrineSluiceGateDiscipline.RimeBreakerPulse, GlacialBrineOreGrade.MithrilWash, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ccf4ff]Queued rime-crust shear breakaway pulse on brine sluice #{sid}.[/color]");
                return true;
            }

            case "flush":
            {
                uint sid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBrineSluiceId;
                _pendingBrineSluiceRequests.Enqueue(new BrineSluiceCommandRequest(
                    BrineSluiceCommandKind.ApplyFlush, sid, SVector3.Zero, GlacialBrineSluiceGateDiscipline.BrineSurgeFlush, GlacialBrineOreGrade.MithrilWash, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#9be4ff]Queued warm concentrated brine spillway flush on brine sluice #{sid}.[/color]");
                return true;
            }

            case "harvest":
            {
                uint sid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBrineSluiceId;
                _pendingBrineSluiceRequests.Enqueue(new BrineSluiceCommandRequest(
                    BrineSluiceCommandKind.HarvestOre, sid, SVector3.Zero, GlacialBrineSluiceGateDiscipline.FullFlume, GlacialBrineOreGrade.MithrilWash, 0.0f, 0.0f));
                _commandChat?.AddLogMessage($"[color=#ffe082]Queued riffle heavy-ore concentrate harvest on brine sluice #{sid}.[/color]");
                return true;
            }

            case "inspect":
            {
                uint targetId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : _inspectedBrineSluiceId;
                _inspectedBrineSluiceId = targetId;
                GlacialBrineSluiceSnapshot snap = LatestGlacialBrineSluiceSnapshot;
                if (TryFindBrineSluiceInSnapshot(snap, targetId, out GlacialBrineSluiceNode s))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#9be4ff]Glacial Brine Sluice #{s.SluiceId} [{s.Status} | {s.GateDiscipline}] " +
                        $"Gate={s.GateOpening01:P0} (SealFrost={s.GateSealFrost01:P0}) | Brine={s.BrineTempC:F1}C (Freeze {s.BrineFreezePointC:F1}C, Salt {s.SalinityMassFrac01:P0}) | " +
                        $"Flow={s.SluiceFlowLps:F1}L/s ({s.JetVelocityMps:F1}m/s) | WeirRime={s.WeirRimeThickness01:P0} (Jam {s.WeirFreezeJam01:P0}) | SpillIce={s.SpillwayIceSheet01:P0} | " +
                        $"Ore [{s.OreGrade}] Rec={s.HeavyOreRecoveredKg:F2}kg (Trap {s.RiffleTrapEfficiency01:P0}) | Sink={s.FrostChillSinkWatts:F0}W ({s.HeatExtractedKj:F1}kJ) | Shear={s.TotalRimeShearedKg:F1}kg ({s.BreakawayCount}x)[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffaa44]Glacial brine sluice #{targetId} not found in active snapshot.[/color]");
                }
                return true;
            }

            case "reset":
                _pendingBrineSluiceRequests.Enqueue(new BrineSluiceCommandRequest(
                    BrineSluiceCommandKind.Reset, 0u, SVector3.Zero, GlacialBrineSluiceGateDiscipline.SealedShut, GlacialBrineOreGrade.IronSilt, 0.0f, 0.0f));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued glacial brine sluices reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /brinesluice [status|spawn [iron|copper|galena|mithril|gold] [salt01]|gate [id] [shut|throttled|full|flush|breaker]|open [id] [0..1]|salinity [id] [0..0.26]|ore [id] [grade]|feed [id] [kg/s]|breakaway [id]|flush [id]|harvest [id]|inspect [id]|reset][/color]");
        return true;
    }

    private static bool TryFindBrineSluiceInSnapshot(
        GlacialBrineSluiceSnapshot snap,
        uint sluiceId,
        out GlacialBrineSluiceNode found)
    {
        if (snap.Initialized)
        {
            int count = Math.Min(snap.SluiceCount, snap.Sluices.Length);
            for (int i = 0; i < count; i++)
            {
                if (snap.Sluices[i].IsActive != 0 && snap.Sluices[i].SluiceId == sluiceId)
                {
                    found = snap.Sluices[i];
                    return true;
                }
            }
        }

        found = default;
        return false;
    }

    private void ApplyBrineSluiceCommandLocked(BrineSluiceCommandRequest req)
    {
        if (_brineSluiceEngine == null) return;
        switch (req.Kind)
        {
            case BrineSluiceCommandKind.Spawn:
            {
                SeedGlacialBrineSluiceVoxels(req.Position);
                uint id = _brineSluiceEngine.RegisterSluice(
                    req.Position,
                    facingYawRad: 0.30f,
                    channelLengthMeters: GlacialBrineSluiceEngine.DefaultChannelLengthMeters,
                    channelWidthMeters: GlacialBrineSluiceEngine.DefaultChannelWidthMeters,
                    sluiceSlopeRad: GlacialBrineSluiceEngine.DefaultSluiceSlopeRad,
                    salinityMassFrac01: req.FloatA,
                    initialBrineTempK: req.FloatB,
                    oreGrade: req.OreGrade,
                    gateDiscipline: req.GateDiscipline,
                    initialWeirRime01: 0.18f);
                if (id != 0u) _inspectedBrineSluiceId = id;
                break;
            }
            case BrineSluiceCommandKind.SetGateDiscipline:
                _brineSluiceEngine.SetGateDiscipline(req.SluiceId, req.GateDiscipline);
                break;
            case BrineSluiceCommandKind.SetGateOpening:
                _brineSluiceEngine.SetGateOpening(req.SluiceId, req.FloatA);
                break;
            case BrineSluiceCommandKind.SetSalinity:
                _brineSluiceEngine.SetSalinity(req.SluiceId, req.FloatA);
                break;
            case BrineSluiceCommandKind.SetOreGrade:
                _brineSluiceEngine.SetOreGrade(req.SluiceId, req.OreGrade);
                break;
            case BrineSluiceCommandKind.SetSlurryFeed:
                _brineSluiceEngine.SetSlurryFeedRate(req.SluiceId, req.FloatA);
                break;
            case BrineSluiceCommandKind.TriggerBreakaway:
                _brineSluiceEngine.TriggerRimeShearBreakaway(req.SluiceId);
                break;
            case BrineSluiceCommandKind.ApplyFlush:
                _brineSluiceEngine.ApplyBrineFlush(req.SluiceId);
                break;
            case BrineSluiceCommandKind.HarvestOre:
                _brineSluiceEngine.HarvestRecoveredOre(req.SluiceId);
                break;
            case BrineSluiceCommandKind.Reset:
                _brineSluiceEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralBrineSluiceAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void SeedGlacialBrineSluiceVoxels(SVector3 anchor)
    {
        if (_voxelWorld == null) return;

        int ix = (int)MathF.Floor(anchor.X);
        int iy = (int)MathF.Floor(anchor.Y);
        int iz = (int)MathF.Floor(anchor.Z);

        CoreVoxel center = _voxelWorld.GetVoxel(ix, iy, iz);
        if (center.IsAir)
        {
            _voxelWorld.SetVoxel(ix, iy, iz, CoreVoxel.CreateFluid(MaterialId.LiquidWater, 262, 0, fluidVolume: 215));
        }

        CoreVoxel saltBank = _voxelWorld.GetVoxel(ix - 1, iy, iz);
        if (saltBank.IsAir)
        {
            _voxelWorld.SetVoxel(ix - 1, iy, iz, CoreVoxel.CreateSolid(MaterialId.RockRockSalt, 261));
        }

        CoreVoxel iceRim = _voxelWorld.GetVoxel(ix + 1, iy, iz);
        if (iceRim.IsAir)
        {
            _voxelWorld.SetVoxel(ix + 1, iy, iz, CoreVoxel.CreateSolid(MaterialId.SolidIce, 259));
        }
    }

    private static GlacialBrineSluiceGateDiscipline ParseGateDiscipline(string token) => token.ToLowerInvariant() switch
    {
        "shut" or "sealed" or "off" => GlacialBrineSluiceGateDiscipline.SealedShut,
        "throttled" or "weir" => GlacialBrineSluiceGateDiscipline.ThrottledWeir,
        "flush" or "surge" => GlacialBrineSluiceGateDiscipline.BrineSurgeFlush,
        "breaker" or "pulse" => GlacialBrineSluiceGateDiscipline.RimeBreakerPulse,
        _ => GlacialBrineSluiceGateDiscipline.FullFlume
    };

    private static GlacialBrineOreGrade ParseOreGrade(string token) => token.ToLowerInvariant() switch
    {
        "iron" or "ironsilt" => GlacialBrineOreGrade.IronSilt,
        "copper" or "coppertailings" => GlacialBrineOreGrade.CopperTailings,
        "galena" or "silver" or "silvergalena" => GlacialBrineOreGrade.SilverGalena,
        "gold" or "goldplacer" => GlacialBrineOreGrade.GoldPlacer,
        _ => GlacialBrineOreGrade.MithrilWash
    };
}
