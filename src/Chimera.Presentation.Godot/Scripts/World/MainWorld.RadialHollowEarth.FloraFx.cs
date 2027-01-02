using System;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// High-detail foreground flora shaders, 0–180m LOD0 octagonal leaf-cluster cards,
/// airborne low-crawling Amethyst Crystal Grove mist volumes,
/// 24-light mushroom/amethyst ground-illumination pool (with closest-light shadows),
/// and radial creature/understory shadow + organic motion sync for Radial Hollow Earth.
/// Allocates 0 bytes in steady-state frame updates.
/// </summary>
public partial class MainWorld
{
    private const int MushroomLightPoolSize = 24;
    private const int MaxShadowedMushroomLights = 1;
    private const float MushroomLightShadowFadeStartMeters = 22.0f;
    private const float MushroomLightShadowMaxDistMeters = 34.0f;
    private const int MaxLod0LeafCards = 8192;
    private const int MaxActiveLod0LeafTrees = 256;
    private const float LeafCardRebuildHysteresisMeters = 8.0f;
    private const int MaxAmethystMistVolumes = 640;
    private const int MaxRadialLocalReflectionOrbs = 6;
    private const float ReflectionProbeMoveHysteresisSq = 2304.0f; // 48.0m displacement squared
    private const float ReflectionProbeFastMoveSpeedSq = 16.0f;     // |vel| > 4.0 m/s blocks probe bakes
    private const double ReflectionProbeBakeCooldownSeconds = 4.0;  // >= 4.0s cooldown between bakes
    private const uint ReflectionProbeSkyTerrainCullMask = 1u;      // Layer 1 only (sky/terrain/far-LOD), excluding Layer 2+ grass/leaf/entity layers
    private const uint RadialFloraFxDetailLayerMask = 1u << 1;      // Layer 2: foreground leaf cards / mist / FX excluded from ReflectionProbes
    private const int MaxRadialHeatWavePlumes = 24;
    private const int MaxRadialSelfLights = 16;
    private const float Lod0LeafDistanceMeters = 180.0f;
    private const float Lod0LeafFadeStartMeters = 148.0f;
    private const float MushroomLightFadeStartMeters = 36.0f;
    private const float MushroomLightFadeEndMeters = 54.0f;
    private const float AmethystMistGridCellMeters = 7.5f;
    private const int AmethystMistGridHalfCells = 10;
    private const float AmethystMistFadeStartMeters = 58.0f;
    private const float AmethystMistMaxDistanceMeters = 78.0f;
    private const float GoldenAngleRad = 2.39996323f;
    private static readonly StringName UniformSphereCenter = new("u_sphere_center");

    private struct RadialGlowAnchor
    {
        public GVector3 Pos;
        public GVector3 Up;
        public float Height;
        public float Radius;
    }

    private MultiMesh? _radialLeafCardMultiMesh;
    private MultiMeshInstance3D? _radialLeafCardMultiMeshInst;
    private ShaderMaterial? _radialLeafCardMaterial;
    private ShaderMaterial? _radialCanopyMaterial;
    private ShaderMaterial? _radialMushroomMaterial;
    private MultiMesh? _radialAmethystMistMultiMesh;
    private MultiMeshInstance3D? _radialAmethystMistMultiMeshInst;
    private ShaderMaterial? _radialAmethystMistMaterial;
    private MultiMesh? _radialAmethystGeodeMultiMesh;
    private MultiMeshInstance3D? _radialAmethystGeodeMultiMeshInst;
    private ShaderMaterial? _radialAmethystGeodeMaterial;
    private MultiMesh? _radialVentHeatWaveMultiMesh;
    private MultiMeshInstance3D? _radialVentHeatWaveInst;
    private ShaderMaterial? _radialVentHeatWaveMaterial;
    private MultiMesh? _radialSurfaceBoulderMultiMesh;
    private MultiMeshInstance3D? _radialSurfaceBoulderMultiMeshInst;
    private ShaderMaterial? _radialSurfaceBoulderMaterial;
    private readonly OmniLight3D?[] _mushroomLightPool = new OmniLight3D?[MushroomLightPoolSize];
    private readonly OmniLight3D?[] _radialSelfLightPool = new OmniLight3D?[MaxRadialSelfLights];
    private readonly ReflectionProbe?[] _radialLocalReflectionOrbs = new ReflectionProbe?[MaxRadialLocalReflectionOrbs];
    private readonly GVector3[] _radialLocalOrbRefreshPos = new GVector3[MaxRadialLocalReflectionOrbs];
    private ReflectionProbe? _radialHeroReflectionOrb;
    private GVector3 _lastRadialHeroProbeRefreshPos = new(float.NaN, 0f, 0f);
    private float[] _radialLeafCardBuffer = new float[MaxLod0LeafCards * AaaGrassSystem.MultiMeshFloatsPerInstance];
    private float[] _radialLeafCardStagingBuffer = new float[MaxLod0LeafCards * AaaGrassSystem.MultiMeshFloatsPerInstance];
    private float[] _amethystMistBuffer = new float[MaxAmethystMistVolumes * AaaGrassSystem.MultiMeshFloatsPerInstance];
    private float[] _amethystMistStagingBuffer = new float[MaxAmethystMistVolumes * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private int[] _lod0LeafTreeSlots = Array.Empty<int>();
    private int _lod0LeafTreeSlotCount;
    private int[] _mushroomCapSlots = Array.Empty<int>();
    private int _mushroomCapSlotCount;
    private int[] _amethystCrystalSlots = Array.Empty<int>();
    private int _amethystCrystalSlotCount;
    private bool _amethystSlotsScanned;
    private RadialGlowAnchor[] _basaltVentAnchors = Array.Empty<RadialGlowAnchor>();
    private int _basaltVentAnchorCount;

    private int[] _stagingLod0LeafTreeSlots = Array.Empty<int>();
    private int _stagingLod0LeafTreeSlotCount;
    private int[] _stagingMushroomCapSlots = Array.Empty<int>();
    private int _stagingMushroomCapSlotCount;
    private int[] _stagingAmethystCrystalSlots = Array.Empty<int>();
    private int _stagingAmethystCrystalSlotCount;
    private RadialGlowAnchor[] _stagingBasaltVentAnchors = Array.Empty<RadialGlowAnchor>();
    private int _stagingBasaltVentAnchorCount;
    private GVector3 _lastLeafCardCamFwd = new(0f, 0f, -1f);
    private GVector3 _lastVentHeatWaveCamPos = new(float.NaN, 0f, 0f);
    private int _lastVentHeatWaveAnchorCount = -1;
    private int[] _activeLod0TreeWatch = new int[MaxActiveLod0LeafTrees];
    private int[] _activeLod0TreeWatchStaging = new int[MaxActiveLod0LeafTrees];
    private int _activeLod0TreeWatchCount;
    private bool _leafCardSliceInProgress;
    private int _leafCardSliceNextTreeIdx;
    private int _leafCardSliceCardIdx;
    private int _leafCardSliceWatchCount;
    private GVector3 _leafCardSliceCamPos;
    private GVector3 _leafCardSliceCamFwd;
    private GVector3 _leafCardSliceMinBounds;
    private GVector3 _leafCardSliceMaxBounds;
    private GVector3 _lastLeafCardCamPos;
    private GVector3 _lastAmethystMistCamPos;
    private bool _floraFxDirty = true;
    private bool _amethystMistDirty = true;
    private bool _amethystMistSliceInProgress;
    private int _amethystMistSliceNextDa;
    private int _amethystMistSliceNextDb;
    private int _amethystMistSliceBaseA;
    private int _amethystMistSliceBaseB;
    private int _amethystMistSliceDomAxis;
    private float _amethystMistSliceDomSign;
    private float _amethystMistSliceCamA;
    private float _amethystMistSliceCamB;
    private float _amethystMistSliceInnerR;
    private float _amethystMistSliceWaterTableR;
    private ulong _amethystMistSliceSeedSalt;
    private GVector3 _amethystMistSliceCamPos;
    private GVector3 _amethystMistSliceSphereCenter;
    private int _amethystMistSliceIdx;
    private ulong _upgradedMantaMatId;
    private ulong _upgradedSporeMoteMatId;
    private ulong _upgradedGrazerMatId;
    private ulong _upgradedTitanGrazerMatId;
    private ulong _upgradedPredatorMatId;
    private ulong _upgradedWyrmMatId;
    private ulong _upgradedStalkerMatId;
    private ulong _upgradedVineMatId;
    private ulong _upgradedMushroomMatId;
    private ulong _upgradedSmallMushroomMatId;
    private bool _floraFxNodesInitialized;
    private ulong _lastFloraFxSimTick = ulong.MaxValue;
    private ShaderMaterial? _radialCrystalSpireMaterial;
    private GVector3 _lastMushroomLightCamPos = new(float.NaN, 0f, 0f);
    private bool _mushroomLightPoolDirty = true;
    private readonly int[] _mushroomLightAssignedSlot = new int[MushroomLightPoolSize];
    private GVector3 _lastSelfLightCamPos = new(float.NaN, 0f, 0f);
    private bool _selfLightPoolDirty = true;
    private int _selfLightSporeRescanCounter;
    private readonly bool[] _selfLightSlotValid = new bool[MaxRadialSelfLights];
    private readonly GVector3[] _selfLightCachedPos = new GVector3[MaxRadialSelfLights];
    private readonly GColor[] _selfLightCachedCol = new GColor[MaxRadialSelfLights];
    private readonly float[] _selfLightCachedRange = new float[MaxRadialSelfLights];
    private readonly float[] _selfLightCachedBaseEnergy = new float[MaxRadialSelfLights];
    private readonly float[] _selfLightCachedPulseBase = new float[MaxRadialSelfLights];
    private readonly float[] _selfLightCachedPulseAmp = new float[MaxRadialSelfLights];
    private readonly float[] _selfLightCachedPulseRate = new float[MaxRadialSelfLights];
    private readonly float[] _selfLightCachedPulsePhase = new float[MaxRadialSelfLights];
    private readonly float[] _selfLightCachedFade = new float[MaxRadialSelfLights];
    private GVector3 _lastReflectionProbesCamPos = new(float.NaN, 0f, 0f);
    private GVector3 _lastReflectionProbesPlayerPos = new(float.NaN, 0f, 0f);
    private double _lastRadialHeroProbeBakeTimeSec = double.NegativeInfinity;
    private readonly double[] _radialLocalOrbLastBakeTimeSec = new double[MaxRadialLocalReflectionOrbs];
    private bool _reflectionProbesDirty = true;
    private bool _hasPendingReflectionProbeRefresh;
    private readonly int[] _localOrbAssignedSlot = new int[MaxRadialLocalReflectionOrbs];
    private uint _radialShadowShaderSyncedMask;
    private bool _radialAllShadowsShadersSynced;
    private PlanetoidShadowAndCryoEngine _radialPlanetoidCryoEngine;
    private ulong _radialPlanetoidCryoSyncedTick = ulong.MaxValue;
    private int _radialPlanetoidCryoStaticPowderCount;
    private readonly CryoColumnSample[] _radialCryoEvalScratch = new CryoColumnSample[4];
    private readonly System.Numerics.Vector3[] _radialCryoProbeScratch = new System.Numerics.Vector3[4];

    private void EnsureRadialPlanetoidCryoInitialized(int prewarmTicks = 0)
    {
        if (_radialPlanetoidCryoEngine.Initialized == 0)
        {
            _radialPlanetoidCryoEngine = PlanetoidShadowAndCryoEngine.CreateForHollowEarth(in _radialHollowConfig);
            _radialPlanetoidCryoEngine.SeedPlanetoidShadowColumns(
                in _radialHollowConfig,
                in _radialPlanetoidField,
                _radialHollowSnapshot.PlayerBody.Position,
                _radialHollowVoxelWorld ?? _radialHollowLoop?.World);
        }
        if (prewarmTicks > 0 && _radialPlanetoidCryoEngine.LastSteppedTick == 0UL)
        {
            var world = _radialHollowVoxelWorld ?? _radialHollowLoop?.World;
            var focus = _radialHollowSnapshot.PlayerBody.Position;
            for (int t = 1; t <= prewarmTicks; t++)
            {
                _radialPlanetoidCryoEngine.Step((ulong)t, in _radialHollowConfig, in _radialPlanetoidField, world, focus);
            }
        }
    }

    private void StepAndSyncRadialPlanetoidCryoVisuals(ulong currentTick, float sunSimTime)
    {
        _radialPlanetoidShadowMat?.SetShaderParameter(UniformSimTime, sunSimTime);
        _radialPlanetoidShadeSnowMat?.SetShaderParameter(UniformSimTime, sunSimTime);
        _radialPlanetoidFrozenRiverMat?.SetShaderParameter(UniformSimTime, sunSimTime);
        _radialPlanetoidRimMistMat?.SetShaderParameter(UniformSimTime, sunSimTime);
        _radialPlanetoidGodRayMat?.SetShaderParameter(UniformSimTime, sunSimTime);
        _radialAvalancheRibbonMat?.SetShaderParameter(UniformSimTime, sunSimTime);
        _radialAvalanchePowderMat?.SetShaderParameter(UniformSimTime, sunSimTime);

        if (_radialPlanetoidField.Count <= 0) return;
        EnsureRadialPlanetoidCryoInitialized();
        if (currentTick == _radialPlanetoidCryoSyncedTick) return;
        _radialPlanetoidCryoSyncedTick = currentTick;

        System.Numerics.Vector3 playerPos = _radialHollowSnapshot.PlayerBody.Position;
        var world = _radialHollowVoxelWorld ?? _radialHollowLoop?.World;
        _radialPlanetoidCryoEngine.Step(currentTick, in _radialHollowConfig, in _radialPlanetoidField, world, playerPos);

        // Zero-GC regional cryo telemetry probe around player & nearest planetoid umbra
        _radialCryoProbeScratch[0] = playerPos;
        for (int p = 0; p < 3; p++)
        {
            if (p < _radialPlanetoidField.Count)
            {
                var entry = _radialPlanetoidField.GetEntry(p);
                System.Numerics.Vector3 dir = System.Numerics.Vector3.Normalize(entry.Center - _radialHollowConfig.SphereCenter);
                float shellR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, dir);
                _radialCryoProbeScratch[p + 1] = _radialHollowConfig.SphereCenter + dir * shellR;
            }
            else
            {
                _radialCryoProbeScratch[p + 1] = playerPos;
            }
        }
        CryoRegionSummary summary = _radialPlanetoidCryoEngine.EvaluateRegion(
            in _radialHollowConfig,
            in _radialPlanetoidField,
            _radialCryoProbeScratch,
            _radialCryoEvalScratch,
            world);
        _ = summary;

        if (_radialAvalanchePowderMultiMesh != null)
        {
            int idx = _radialPlanetoidCryoStaticPowderCount;
            int maxPow = _radialAvalanchePowderMultiMesh.InstanceCount;
            GVector3 sphereCenter = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);
            for (int a = 0; a < PlanetoidShadowAndCryoEngine.MaxAvalanchePackets && idx < maxPow; a++)
            {
                CryoAvalanchePacket pkt = _radialPlanetoidCryoEngine.Avalanches[a];
                if (pkt.Active == 0) continue;
                GVector3 pos = new(pkt.CurrentPosition.X, pkt.CurrentPosition.Y, pkt.CurrentPosition.Z);
                GVector3 up = (sphereCenter - pos);
                up = up.LengthSquared() > 1e-4f ? up.Normalized() : GVector3.Up;
                GVector3 fwd = new(pkt.SlideDirection.X, pkt.SlideDirection.Y, pkt.SlideDirection.Z);
                float w = Math.Clamp(pkt.WidthMeters, 2.0f, 12.0f);
                Basis b = BuildRightHandedBasis(up, fwd, new GVector3(w, w * 0.85f, w * 1.25f));
                _radialAvalanchePowderMultiMesh.SetInstanceTransform(idx, new Transform3D(b, pos + up * (w * 0.35f)));
                _radialAvalanchePowderMultiMesh.SetInstanceColor(idx, new GColor(0.95f, 0.99f, 1.0f, Math.Clamp(pkt.RemainingMassMeters + 0.35f, 0.25f, 0.90f)));
                _radialAvalanchePowderMultiMesh.SetInstanceCustomData(idx++, new GColor((a * 0.23f) % 1.0f, pkt.SpeedMs * 0.25f, 1.0f, 1.0f));
            }
            _radialAvalanchePowderMultiMesh.VisibleInstanceCount = idx;
        }
    }

    private void ResetRadialFloraFxSlots(int maxTrees)
    {
        int cap = Math.Max(1, maxTrees);
        if (_lod0LeafTreeSlots.Length < cap) _lod0LeafTreeSlots = new int[cap];
        if (_mushroomCapSlots.Length < cap) _mushroomCapSlots = new int[cap];
        if (_amethystCrystalSlots.Length < cap) _amethystCrystalSlots = new int[cap];
        _lod0LeafTreeSlotCount = 0;
        _mushroomCapSlotCount = 0;
        _amethystCrystalSlotCount = 0;
        _amethystSlotsScanned = false;
        _basaltVentAnchorCount = 0;
        _lastVentHeatWaveAnchorCount = -1;
        _activeLod0TreeWatchCount = 0;
        _leafCardSliceInProgress = false;
        _leafCardSliceNextTreeIdx = 0;
        _leafCardSliceCardIdx = 0;
        _leafCardSliceWatchCount = 0;
        _floraFxDirty = true;
        _amethystMistDirty = true;
        _amethystMistSliceInProgress = false;
        _floraFxNodesInitialized = false;
        _lastFloraFxSimTick = ulong.MaxValue;
        _radialCrystalSpireMaterial = null;
        _mushroomLightPoolDirty = true;
        _lastMushroomLightCamPos = new GVector3(float.NaN, 0f, 0f);
        Array.Fill(_mushroomLightAssignedSlot, -1);
        _selfLightPoolDirty = true;
        _lastSelfLightCamPos = new GVector3(float.NaN, 0f, 0f);
        _selfLightSporeRescanCounter = 0;
        Array.Clear(_selfLightSlotValid, 0, _selfLightSlotValid.Length);
        _reflectionProbesDirty = true;
        _hasPendingReflectionProbeRefresh = false;
        _lastReflectionProbesCamPos = new GVector3(float.NaN, 0f, 0f);
        _lastReflectionProbesPlayerPos = new GVector3(float.NaN, 0f, 0f);
        _lastRadialHeroProbeBakeTimeSec = double.NegativeInfinity;
        Array.Fill(_radialLocalOrbLastBakeTimeSec, double.NegativeInfinity);
        Array.Fill(_localOrbAssignedSlot, -1);
        _radialShadowShaderSyncedMask = 0;
        _radialAllShadowsShadersSynced = false;
        _radialSwampErdtreeDirty = true;
    }

    private static void RegisterRadialBasaltVentAnchorInto(
        ref RadialGlowAnchor[] anchors,
        ref int count,
        GVector3 rootPos,
        GVector3 up,
        float height,
        float radius)
    {
        if (count >= anchors.Length)
        {
            int nextLen = Math.Max(64, anchors.Length * 2);
            Array.Resize(ref anchors, nextLen);
        }
        anchors[count++] = new RadialGlowAnchor
        {
            Pos = rootPos,
            Up = up,
            Height = height,
            Radius = radius
        };
    }

    private void RegisterRadialBasaltVentAnchor(GVector3 rootPos, GVector3 up, float height, float radius)
    {
        RegisterRadialBasaltVentAnchorInto(ref _basaltVentAnchors, ref _basaltVentAnchorCount, rootPos, up, height, radius);
    }

    private static void RegisterRadialFloraFxSlotInto(
        int floraSlotIdx,
        RadialFloraArchetype archetype,
        int[] lod0TreeSlots,
        ref int lod0TreeSlotCount,
        int[] mushroomCapSlots,
        ref int mushroomCapSlotCount,
        int[] amethystCrystalSlots,
        ref int amethystCrystalSlotCount)
    {
        if (floraSlotIdx < 0) return;
        if (archetype is RadialFloraArchetype.MegafaunaHomeTree
            or RadialFloraArchetype.GiantRedwoodSpire
            or RadialFloraArchetype.SpiralJunglePalm
            or RadialFloraArchetype.AlpineConiferPine)
        {
            if (lod0TreeSlotCount < lod0TreeSlots.Length)
            {
                lod0TreeSlots[lod0TreeSlotCount++] = floraSlotIdx;
            }
        }
        else if (archetype == RadialFloraArchetype.BioluminescentMushroom)
        {
            if (mushroomCapSlotCount < mushroomCapSlots.Length)
            {
                mushroomCapSlots[mushroomCapSlotCount++] = floraSlotIdx;
            }
        }
        else if (archetype == RadialFloraArchetype.AmethystCrystalSpire)
        {
            if (amethystCrystalSlotCount < amethystCrystalSlots.Length)
            {
                amethystCrystalSlots[amethystCrystalSlotCount++] = floraSlotIdx;
            }
        }
    }

    private void RegisterRadialFloraFxSlot(int floraSlotIdx, RadialFloraArchetype archetype)
    {
        RegisterRadialFloraFxSlotInto(
            floraSlotIdx,
            archetype,
            _lod0LeafTreeSlots,
            ref _lod0LeafTreeSlotCount,
            _mushroomCapSlots,
            ref _mushroomCapSlotCount,
            _amethystCrystalSlots,
            ref _amethystCrystalSlotCount);
    }

    private void CommitStagingFloraFxToLive()
    {
        (_lod0LeafTreeSlots, _stagingLod0LeafTreeSlots) = (_stagingLod0LeafTreeSlots, _lod0LeafTreeSlots);
        _lod0LeafTreeSlotCount = _stagingLod0LeafTreeSlotCount;
        (_mushroomCapSlots, _stagingMushroomCapSlots) = (_stagingMushroomCapSlots, _mushroomCapSlots);
        _mushroomCapSlotCount = _stagingMushroomCapSlotCount;
        (_amethystCrystalSlots, _stagingAmethystCrystalSlots) = (_stagingAmethystCrystalSlots, _amethystCrystalSlots);
        _amethystCrystalSlotCount = _stagingAmethystCrystalSlotCount;
        _amethystSlotsScanned = true;
        (_basaltVentAnchors, _stagingBasaltVentAnchors) = (_stagingBasaltVentAnchors, _basaltVentAnchors);
        _basaltVentAnchorCount = _stagingBasaltVentAnchorCount;
        _lastVentHeatWaveAnchorCount = -1;
        _activeLod0TreeWatchCount = 0;
        _leafCardSliceInProgress = false;
        _leafCardSliceNextTreeIdx = 0;
        _leafCardSliceCardIdx = 0;
        _leafCardSliceWatchCount = 0;
        _floraFxDirty = true;
        _amethystMistDirty = true;
        _mushroomLightPoolDirty = true;
        _selfLightPoolDirty = true;
        _reflectionProbesDirty = true;
        _hasPendingReflectionProbeRefresh = false;
        _lastMushroomLightCamPos = new GVector3(float.NaN, 0f, 0f);
        _lastSelfLightCamPos = new GVector3(float.NaN, 0f, 0f);
        _lastReflectionProbesCamPos = new GVector3(float.NaN, 0f, 0f);
        Array.Fill(_mushroomLightAssignedSlot, -1);
        Array.Clear(_selfLightSlotValid, 0, _selfLightSlotValid.Length);
        Array.Fill(_localOrbAssignedSlot, -1);
        _radialSwampErdtreeDirty = true;
    }

    private void UpdateRadialFloraFx(System.Numerics.Vector3 playerPos)
    {
        if (!_radialFloraTrackingReady || _radialHollowRoot == null) return;
        if (!_floraFxNodesInitialized && !IsInstanceValid(_radialHollowRoot)) return;

        GVector3 camPos = _cameraController?.Camera != null
            ? _cameraController.Camera.GlobalPosition
            : new GVector3(playerPos.X, playerPos.Y, playerPos.Z);

        GVector3 sphereCenter = new(
            _radialHollowConfig.SphereCenter.X,
            _radialHollowConfig.SphereCenter.Y,
            _radialHollowConfig.SphereCenter.Z);

        if (!_floraFxNodesInitialized)
        {
            if (!IsInstanceValid(_radialHollowRoot)) return;
            EnsureAmethystCrystalSlotsScannedUnsafe();
            EnsureRadialLeafCardLayerInitialized(sphereCenter);
            EnsureRadialAmethystMistLayerInitialized();
            EnsureMushroomLightPoolInitialized();
            EnsureRadialReflectionProbesInitialized();
            EnsureRadialVentHeatWaveInitialized();
            EnsureRadialSelfLightPoolInitialized();
            _radialLeafCardMaterial?.SetShaderParameter(UniformSphereCenter, sphereCenter);
            _radialCanopyMaterial?.SetShaderParameter(UniformSphereCenter, sphereCenter);
            _radialMushroomMaterial?.SetShaderParameter(UniformSphereCenter, sphereCenter);
            _radialCrystalSpireMaterial = _radialCrystalSpireMultiMeshInst?.MaterialOverride as ShaderMaterial;
            _floraFxNodesInitialized = true;
        }

        ulong simTick = _radialHollowSnapshot.LastTick;
        bool simTimeChanged = simTick != _lastFloraFxSimTick;
        float simTime = simTick * Chimera.Core.Common.SimulationConstants.FixedMicroDeltaTime;
        if (simTimeChanged)
        {
            _lastFloraFxSimTick = simTick;
            _radialCrystalSpireMaterial?.SetShaderParameter(UniformSimTime, simTime);
            _radialAmethystGeodeMaterial?.SetShaderParameter(UniformSimTime, simTime);
            _radialVentHeatWaveMaterial?.SetShaderParameter(UniformSimTime, simTime);
            _radialSwampCanopyMat?.SetShaderParameter(UniformSimTime, simTime);
            _radialErdtreeCanopyMat?.SetShaderParameter(UniformSimTime, simTime);
            _radialVineCurtainMat?.SetShaderParameter(UniformSimTime, simTime);
        }
        if (_radialSwampErdtreeDirty && _radialInitialTreesBuilt)
        {
            RebuildSwampErdtreeAndVineLayersUnsafe();
        }

        bool startupUnfilled = !_grassAndDetailNodesInitialized ||
            (_radialLeafCardMultiMesh != null && _radialLeafCardMultiMesh.VisibleInstanceCount == 0 && _lod0LeafTreeSlotCount > 0) ||
            (_radialGrassLod0Mm != null && _radialGrassLod0Mm.VisibleInstanceCount == 0);
        long fxStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        long fxBudgetTicks = (long)((startupUnfilled ? 0.60 : 0.20) * System.Diagnostics.Stopwatch.Frequency / 1000.0);
        long fxDeadlineTicks = fxStartTicks + fxBudgetTicks;

        UpdateMushroomLightPoolUnsafe(camPos);
        UpdateRadialSelfLightPoolUnsafe(camPos, simTime, simTimeChanged);
        UpdateRadialReflectionProbesUnsafe(camPos, playerPos, sphereCenter);
        UpdateRadialVentHeatWavesUnsafe(camPos);

        bool leafBusyBefore = _leafCardSliceInProgress;
        UpdateRadialLeafCardsUnsafe(camPos, fxDeadlineTicks);
        bool leafRanHeavy = leafBusyBefore || _leafCardSliceInProgress;

        bool mistRanHeavy = false;
        if ((!leafRanHeavy || startupUnfilled) && System.Diagnostics.Stopwatch.GetTimestamp() < fxDeadlineTicks)
        {
            bool mistBusyBefore = _amethystMistSliceInProgress;
            UpdateAmethystMistUnsafe(camPos, sphereCenter, fxDeadlineTicks);
            mistRanHeavy = mistBusyBefore || _amethystMistSliceInProgress;
        }
        bool allowGrassHeavy = !_grassAndDetailNodesInitialized ||
            ((!leafRanHeavy && !mistRanHeavy || startupUnfilled) && System.Diagnostics.Stopwatch.GetTimestamp() < fxDeadlineTicks);
        UpdateRadialGrassAndDetailUnsafe(camPos, sphereCenter, simTimeChanged, allowGrassHeavy, fxDeadlineTicks);
        if (!_radialAllShadowsShadersSynced)
        {
            SyncRadialCreatureAndUnderstoryShadowsAndMotionUnsafe(sphereCenter);
        }
    }

    private void EnsureAmethystCrystalSlotsScannedUnsafe()
    {
        if (_amethystSlotsScanned) return;
        _amethystSlotsScanned = true;
        _amethystCrystalSlotCount = 0;
        int activeCount = _radialActiveFloraCount;
        if (_amethystCrystalSlots.Length < activeCount)
        {
            _amethystCrystalSlots = new int[Math.Max(1, activeCount)];
        }
        for (int i = 0; i < activeCount; i++)
        {
            if (_radialFloraSlots[i].Archetype == RadialFloraArchetype.AmethystCrystalSpire)
            {
                _amethystCrystalSlots[_amethystCrystalSlotCount++] = i;
            }
        }
    }

    private void EnsureRadialLeafCardLayerInitialized(GVector3 sphereCenter)
    {
        if (_radialLeafCardMultiMeshInst != null && IsInstanceValid(_radialLeafCardMultiMeshInst)) return;

        _radialLeafCardMaterial = CreateRadialLeafCardShaderMaterial(sphereCenter);
        _radialLeafCardMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            InstanceCount = MaxLod0LeafCards,
            VisibleInstanceCount = 0,
            Mesh = BuildOctagonalLeafCardMesh()
        };
        _radialLeafCardMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "RadialForegroundLeafCards",
            Multimesh = _radialLeafCardMultiMesh,
            MaterialOverride = _radialLeafCardMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Layers = RadialFloraFxDetailLayerMask
        };
        _radialHollowRoot!.AddChild(_radialLeafCardMultiMeshInst);
        _floraFxDirty = true;
    }

    private void EnsureRadialAmethystMistLayerInitialized()
    {
        if (_radialAmethystMistMultiMeshInst != null && IsInstanceValid(_radialAmethystMistMultiMeshInst)) return;

        _radialAmethystMistMaterial = CreateAmethystMistShaderMaterial();
        _radialAmethystMistMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            InstanceCount = MaxAmethystMistVolumes,
            VisibleInstanceCount = 0,
            Mesh = BuildAmethystMistVolumeMesh()
        };
        _radialAmethystMistMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "RadialAmethystAirborneMist",
            Multimesh = _radialAmethystMistMultiMesh,
            MaterialOverride = _radialAmethystMistMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Layers = RadialFloraFxDetailLayerMask,
            ExtraCullMargin = 16.0f
        };
        _radialHollowRoot!.AddChild(_radialAmethystMistMultiMeshInst);
        _amethystMistDirty = true;
    }

    private void EnsureMushroomLightPoolInitialized()
    {
        for (int i = 0; i < MushroomLightPoolSize; i++)
        {
            if (_mushroomLightPool[i] != null && IsInstanceValid(_mushroomLightPool[i])) continue;

            var light = new OmniLight3D
            {
                Name = $"RadialMushroomGlowLight_{i}",
                ShadowEnabled = false,
                OmniShadowMode = OmniLight3D.ShadowMode.DualParaboloid,
                ShadowBias = 0.06f,
                ShadowNormalBias = 1.35f,
                ShadowBlur = 1.25f,
                ShadowOpacity = 0.88f,
                OmniRange = 18.0f,
                OmniAttenuation = 0.85f,
                LightEnergy = 0.0f,
                LightSpecular = 0.35f,
                LightBakeMode = Light3D.BakeMode.Disabled,
                Visible = false
            };
            _radialHollowRoot!.AddChild(light);
            _mushroomLightPool[i] = light;
        }
    }

    private void UpdateMushroomLightPoolUnsafe(GVector3 camPos)
    {
        if (!_mushroomLightPoolDirty &&
            !float.IsNaN(_lastMushroomLightCamPos.X) &&
            camPos.DistanceSquaredTo(_lastMushroomLightCamPos) < (1.25f * 1.25f))
        {
            return;
        }
        _lastMushroomLightCamPos = camPos;
        _mushroomLightPoolDirty = false;

        Span<float> bestDistSq = stackalloc float[MushroomLightPoolSize];
        Span<int> bestSlots = stackalloc int[MushroomLightPoolSize];
        for (int k = 0; k < MushroomLightPoolSize; k++)
        {
            bestDistSq[k] = MushroomLightFadeEndMeters * MushroomLightFadeEndMeters;
            bestSlots[k] = -1;
        }

        int activeCount = _radialActiveFloraCount;
        for (int i = 0; i < _mushroomCapSlotCount; i++)
        {
            int slotIdx = _mushroomCapSlots[i];
            if ((uint)slotIdx >= (uint)activeCount) continue;
            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            if (slot.State != RadialFloraHarvestState.Intact) continue;

            GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            GVector3 rootPos = slot.TrunkSlot >= 0
                ? slot.BaseTrunkTransform.Origin
                : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
            GVector3 capPos = rootPos + up * (slot.TrunkHeight * 0.96f);
            float dSq = capPos.DistanceSquaredTo(camPos);
            if (dSq >= bestDistSq[MushroomLightPoolSize - 1]) continue;

            int insertAt = MushroomLightPoolSize - 1;
            while (insertAt > 0 && dSq < bestDistSq[insertAt - 1])
            {
                bestDistSq[insertAt] = bestDistSq[insertAt - 1];
                bestSlots[insertAt] = bestSlots[insertAt - 1];
                insertAt--;
            }
            bestDistSq[insertAt] = dSq;
            bestSlots[insertAt] = slotIdx;
        }

        for (int i = 0; i < _amethystCrystalSlotCount; i++)
        {
            int slotIdx = _amethystCrystalSlots[i];
            if ((uint)slotIdx >= (uint)activeCount) continue;
            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            if (slot.State != RadialFloraHarvestState.Intact) continue;

            GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            GVector3 rootPos = slot.SecondarySlot >= 0
                ? slot.BaseSecondaryTransform.Origin
                : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
            GVector3 glowAnchor = rootPos + up * Math.Clamp(slot.TrunkHeight * 0.36f, 0.75f, 2.40f);
            float dSq = glowAnchor.DistanceSquaredTo(camPos);
            if (dSq >= bestDistSq[MushroomLightPoolSize - 1]) continue;

            int insertAt = MushroomLightPoolSize - 1;
            while (insertAt > 0 && dSq < bestDistSq[insertAt - 1])
            {
                bestDistSq[insertAt] = bestDistSq[insertAt - 1];
                bestSlots[insertAt] = bestSlots[insertAt - 1];
                insertAt--;
            }
            bestDistSq[insertAt] = dSq;
            bestSlots[insertAt] = slotIdx;
        }

        for (int k = 0; k < MushroomLightPoolSize; k++)
        {
            OmniLight3D? light = _mushroomLightPool[k];
            if (light == null || !IsInstanceValid(light)) continue;

            int slotIdx = bestSlots[k];
            if (slotIdx < 0)
            {
                if (_mushroomLightAssignedSlot[k] != -1)
                {
                    _mushroomLightAssignedSlot[k] = -1;
                    if (light.ShadowEnabled) light.ShadowEnabled = false;
                    if (light.Visible)
                    {
                        light.LightEnergy = 0.0f;
                        light.Visible = false;
                    }
                }
                continue;
            }

            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            float dist = MathF.Sqrt(bestDistSq[k]);
            float t = Math.Clamp((dist - MushroomLightFadeStartMeters) / (MushroomLightFadeEndMeters - MushroomLightFadeStartMeters), 0.0f, 1.0f);
            float fade = 1.0f - (t * t * (3.0f - 2.0f * t));

            if (fade <= 0.01f)
            {
                if (_mushroomLightAssignedSlot[k] != -1 || light.Visible)
                {
                    _mushroomLightAssignedSlot[k] = -1;
                    light.ShadowOpacity = 0.0f;
                    light.LightEnergy = 0.0f;
                    light.Visible = false;
                }
                continue;
            }

            if (k < MaxShadowedMushroomLights)
            {
                if (!light.ShadowEnabled) light.ShadowEnabled = true;
                if (dist < MushroomLightShadowMaxDistMeters && fade > 0.04f)
                {
                    float shT = Math.Clamp(
                        (dist - MushroomLightShadowFadeStartMeters) / (MushroomLightShadowMaxDistMeters - MushroomLightShadowFadeStartMeters),
                        0.0f, 1.0f);
                    light.ShadowOpacity = 0.88f * (1.0f - (shT * shT * (3.0f - 2.0f * shT)));
                }
                else
                {
                    light.ShadowOpacity = 0.0f;
                }
            }

            bool slotChanged = _mushroomLightAssignedSlot[k] != slotIdx;
            if (slot.Archetype == RadialFloraArchetype.AmethystCrystalSpire)
            {
                if (slotChanged)
                {
                    GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
                    if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
                    GVector3 rootPos = slot.SecondarySlot >= 0
                        ? slot.BaseSecondaryTransform.Origin
                        : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
                    float undersideOffset = Math.Clamp(slot.TrunkHeight * 0.36f, 0.75f, 2.40f);
                    light.Position = rootPos + up * undersideOffset;
                    light.OmniRange = Math.Clamp(8.5f + slot.TrunkHeight * 0.75f, 9.5f, 14.5f);
                    light.OmniAttenuation = 1.35f;
                    light.LightColor = new GColor(
                        Math.Clamp(slot.BaseTint.R * 1.34f, 0.60f, 1.0f),
                        Math.Clamp(slot.BaseTint.G * 1.05f, 0.18f, 0.52f),
                        Math.Clamp(slot.BaseTint.B * 1.15f, 0.86f, 1.0f));
                    light.Visible = true;
                    _mushroomLightAssignedSlot[k] = slotIdx;
                }
                light.LightEnergy = (0.90f + 0.42f * slot.Bioluminescence01) * fade;
            }
            else
            {
                bool isPinkMagenta = slot.BaseTint.R > 0.35f;
                float pinkEnergyBoost = isPinkMagenta ? 1.12f : 1.0f;
                if (slotChanged)
                {
                    GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
                    if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
                    GVector3 rootPos = slot.TrunkSlot >= 0
                        ? slot.BaseTrunkTransform.Origin
                        : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
                    GVector3 capPos = rootPos + up * (slot.TrunkHeight * 0.96f);
                    float underCapDrop = Math.Clamp(slot.TrunkHeight * 0.30f, 0.75f, 2.15f);
                    light.Position = capPos - up * underCapDrop;
                    light.OmniRange = Math.Clamp(8.5f + slot.TrunkHeight * 0.85f, 9.5f, 14.5f);
                    light.OmniAttenuation = 1.35f;
                    light.LightColor = isPinkMagenta
                        ? new GColor(
                            Math.Clamp(slot.BaseTint.R * 1.28f, 0.72f, 1.0f),
                            Math.Clamp(slot.BaseTint.G * 1.06f, 0.16f, 0.52f),
                            Math.Clamp(slot.BaseTint.B * 1.18f, 0.78f, 1.0f))
                        : new GColor(
                            Math.Clamp(slot.BaseTint.R * 1.18f, 0.12f, 1.0f),
                            Math.Clamp(slot.BaseTint.G * 1.14f, 0.14f, 1.0f),
                            Math.Clamp(slot.BaseTint.B * 1.18f, 0.22f, 1.0f));
                    light.Visible = true;
                    _mushroomLightAssignedSlot[k] = slotIdx;
                }
                light.LightEnergy = (0.96f * pinkEnergyBoost + 0.47f * slot.Bioluminescence01) * fade;
            }
        }
    }

    private void UpdateRadialLeafCardsUnsafe(GVector3 camPos, long fxDeadlineTicks)
    {
        if (_radialLeafCardMultiMesh == null) return;

        Camera3D? cam = _cameraController?.Camera ?? GetViewport()?.GetCamera3D();
        GVector3 camFwd = cam != null ? -cam.GlobalTransform.Basis.Z.Normalized() : _lastLeafCardCamFwd;

        if (_floraFxDirty)
        {
            _leafCardSliceInProgress = false;
        }

        if (!_leafCardSliceInProgress)
        {
            bool anyWatchedFelled = false;
            for (int w = 0; w < _activeLod0TreeWatchCount; w++)
            {
                int sIdx = _activeLod0TreeWatch[w];
                if ((uint)sIdx >= (uint)_radialActiveFloraCount || _radialFloraSlots[sIdx].State != RadialFloraHarvestState.Intact)
                {
                    anyWatchedFelled = true;
                    break;
                }
            }

            bool camTurned = cam != null && camFwd.Dot(_lastLeafCardCamFwd) < 0.935f;

            if (!_floraFxDirty && !anyWatchedFelled && !camTurned &&
                camPos.DistanceSquaredTo(_lastLeafCardCamPos) < (LeafCardRebuildHysteresisMeters * LeafCardRebuildHysteresisMeters))
            {
                return;
            }

            _lastLeafCardCamPos = camPos;
            _lastLeafCardCamFwd = camFwd;
            _floraFxDirty = false;
            _leafCardSliceInProgress = true;
            _leafCardSliceNextTreeIdx = 0;
            _leafCardSliceCardIdx = 0;
            _leafCardSliceWatchCount = 0;
            _leafCardSliceCamPos = camPos;
            _leafCardSliceCamFwd = camFwd;
            _leafCardSliceMinBounds = new GVector3(float.MaxValue, float.MaxValue, float.MaxValue);
            _leafCardSliceMaxBounds = new GVector3(float.MinValue, float.MinValue, float.MinValue);
        }

        long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        double budgetMs = _radialLeafCardMultiMesh.VisibleInstanceCount == 0 ? 0.55 : 0.18;
        long localDeadline = startTicks + (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
        long deadlineTicks = Math.Min(localDeadline, fxDeadlineTicks);

        bool hasFrustum = cam != null;
        Span<Plane> frustum = stackalloc Plane[5];
        if (hasFrustum)
        {
            ExtractZeroAllocFrustumPlanes(cam!, frustum);
        }
        GVector3 sliceCamPos = _leafCardSliceCamPos;
        System.Numerics.Vector3 sCamPos = new(sliceCamPos.X, sliceCamPos.Y, sliceCamPos.Z);
        float maxDistSq = Lod0LeafDistanceMeters * Lod0LeafDistanceMeters;
        const float nearKeepSq = 28.0f * 28.0f;
        int cardIdx = _leafCardSliceCardIdx;
        int activeCount = _radialActiveFloraCount;
        GVector3 minBounds = _leafCardSliceMinBounds;
        GVector3 maxBounds = _leafCardSliceMaxBounds;
        int i = _leafCardSliceNextTreeIdx;
        int treesSinceBudgetCheck = 0;
        bool processedAny = false;

        for (; i < _lod0LeafTreeSlotCount && cardIdx < MaxLod0LeafCards; i++)
        {
            if (processedAny && (treesSinceBudgetCheck & 3) == 0 &&
                System.Diagnostics.Stopwatch.GetTimestamp() >= deadlineTicks)
            {
                _leafCardSliceNextTreeIdx = i;
                _leafCardSliceCardIdx = cardIdx;
                _leafCardSliceMinBounds = minBounds;
                _leafCardSliceMaxBounds = maxBounds;
                return;
            }
            treesSinceBudgetCheck++;
            processedAny = true;

            int slotIdx = _lod0LeafTreeSlots[i];
            if ((uint)slotIdx >= (uint)activeCount) continue;
            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            if (slot.State != RadialFloraHarvestState.Intact) continue;

            GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            GVector3 rootPos = slot.TrunkSlot >= 0
                ? slot.BaseTrunkTransform.Origin
                : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
            bool isConical = slot.Archetype is RadialFloraArchetype.GiantRedwoodSpire or RadialFloraArchetype.AlpineConiferPine;
            float canopyCenterFactor = slot.Archetype switch
            {
                RadialFloraArchetype.GiantRedwoodSpire => 0.90f,
                RadialFloraArchetype.AlpineConiferPine => 0.80f,
                RadialFloraArchetype.SpiralJunglePalm => 0.96f,
                _ => 0.88f
            };
            GVector3 canopyCenter = rootPos + up * (slot.TrunkHeight * canopyCenterFactor);

            float dSq = canopyCenter.DistanceSquaredTo(sliceCamPos);
            if (dSq > maxDistSq) continue;

            if (hasFrustum && dSq > nearKeepSq)
            {
                // Generous margin (+24 deg equivalent) so smooth turns up to 20 deg never pop
                float padR = slot.CanopyRadius * 1.8f + 16.0f;
                bool inView = true;
                for (int p = 0; p < 5; p++)
                {
                    if (frustum[p].DistanceTo(canopyCenter) < -padR)
                    {
                        inView = false;
                        break;
                    }
                }
                if (!inView) continue;
                if (dSq > (120.0f * 120.0f) && IsSphereOccludedByConcaveHiZ(sCamPos, new System.Numerics.Vector3(canopyCenter.X, canopyCenter.Y, canopyCenter.Z), padR))
                {
                    continue;
                }
            }

            if (_leafCardSliceWatchCount < MaxActiveLod0LeafTrees)
            {
                _activeLod0TreeWatchStaging[_leafCardSliceWatchCount++] = slotIdx;
            }

            float dist = MathF.Sqrt(dSq);
            float fadeT = Math.Clamp((dist - Lod0LeafFadeStartMeters) / (Lod0LeafDistanceMeters - Lod0LeafFadeStartMeters), 0.0f, 1.0f);
            float distFadeScale = 1.0f - (fadeT * fadeT * (3.0f - 2.0f * fadeT));
            if (distFadeScale <= 0.02f) continue;

            int cardsForTree = slot.Archetype switch
            {
                RadialFloraArchetype.MegafaunaHomeTree => 56,
                RadialFloraArchetype.GiantRedwoodSpire => 48,
                RadialFloraArchetype.SpiralJunglePalm => 36,
                RadialFloraArchetype.AlpineConiferPine => 32,
                _ => 32
            };
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 t1 = refFwd.Cross(up).Normalized();
            GVector3 t2 = up.Cross(t1).Normalized();
            float radiusRatio = slot.Archetype switch
            {
                RadialFloraArchetype.MegafaunaHomeTree => 0.56f,
                RadialFloraArchetype.GiantRedwoodSpire => 0.54f,
                RadialFloraArchetype.AlpineConiferPine => 0.52f,
                _ => 0.62f
            };
            float baseCardSize = MathF.Max(0.95f, slot.CanopyRadius * radiusRatio) * distFadeScale;
            float vertSpan = isConical
                ? MathF.Max(slot.CanopyRadius * 0.78f, slot.TrunkHeight * 0.36f)
                : slot.CanopyRadius * 0.52f;

            for (int c = 0; c < cardsForTree && cardIdx < MaxLod0LeafCards; c++)
            {
                float frac = (c + 0.5f) / cardsForTree;
                float phi = c * GoldenAngleRad + slot.ColorHue01 * TwoPiTrees;
                float elev = isConical ? (-0.48f + frac * 1.10f) : (-0.32f + frac * 1.16f);
                float horizR = isConical
                    ? (1.08f - 0.72f * frac)
                    : MathF.Sqrt(MathF.Max(0.12f, 1.0f - elev * elev * 0.58f));

                GVector3 radialH = t1 * MathF.Cos(phi) + t2 * MathF.Sin(phi);
                float ringRadius = slot.CanopyRadius * (0.78f + ((c & 1) == 0 ? 0.34f : 0.14f)) * horizR;
                float vertOffset = vertSpan * elev;
                GVector3 cardPos = canopyCenter + radialH * ringRadius + up * vertOffset;

                GVector3 sphereN = (cardPos - canopyCenter + up * (slot.CanopyRadius * 0.18f)).Normalized();
                GVector3 toCam = (sliceCamPos - cardPos).Normalized();
                GVector3 cardZ = (sphereN * 0.62f + toCam * 0.38f).Normalized();
                if (cardZ.LengthSquared() < 1e-6f) cardZ = sphereN;

                GVector3 cardX = up.Cross(cardZ);
                if (cardX.LengthSquared() < 1e-5f) cardX = t1.Cross(cardZ);
                cardX = cardX.Normalized();
                GVector3 cardY = cardZ.Cross(cardX).Normalized();

                // Right-handed basis: det([cardX, cardY, cardZ]) = dot(cardX, cross(cardY, cardZ)) = +1
                float cardScale = baseCardSize * (0.82f + (c % 4) * 0.11f);
                Basis cardBasis = new Basis(cardX, cardY, cardZ).ScaledLocal(new GVector3(cardScale, cardScale, cardScale));

                float tintMul = 0.84f + 0.28f * frac;
                GColor cardCol = new(
                    Math.Clamp(slot.BaseTint.R * tintMul, 0.04f, 1.0f),
                    Math.Clamp(slot.BaseTint.G * tintMul, 0.04f, 1.0f),
                    Math.Clamp(slot.BaseTint.B * tintMul, 0.04f, 1.0f),
                    1.0f);
                float phase01 = ((c * 0.173f) + slot.ColorHue01) % 1.0f;

                GColor customData = new(
                    sphereN.X * 0.5f + 0.5f,
                    sphereN.Y * 0.5f + 0.5f,
                    sphereN.Z * 0.5f + 0.5f,
                    phase01);
                AaaGrassSystem.WriteMultiMeshInstance(_radialLeafCardStagingBuffer, cardIdx++, in cardBasis, in cardPos, in cardCol, in customData);

                if (cardPos.X < minBounds.X) minBounds.X = cardPos.X;
                if (cardPos.Y < minBounds.Y) minBounds.Y = cardPos.Y;
                if (cardPos.Z < minBounds.Z) minBounds.Z = cardPos.Z;
                if (cardPos.X > maxBounds.X) maxBounds.X = cardPos.X;
                if (cardPos.Y > maxBounds.Y) maxBounds.Y = cardPos.Y;
                if (cardPos.Z > maxBounds.Z) maxBounds.Z = cardPos.Z;
            }

            if (System.Diagnostics.Stopwatch.GetTimestamp() >= deadlineTicks &&
                (i + 1) < _lod0LeafTreeSlotCount && cardIdx < MaxLod0LeafCards)
            {
                _leafCardSliceNextTreeIdx = i + 1;
                _leafCardSliceCardIdx = cardIdx;
                _leafCardSliceMinBounds = minBounds;
                _leafCardSliceMaxBounds = maxBounds;
                return;
            }
        }

        _leafCardSliceInProgress = false;
        (_radialLeafCardBuffer, _radialLeafCardStagingBuffer) = (_radialLeafCardStagingBuffer, _radialLeafCardBuffer);
        (_activeLod0TreeWatch, _activeLod0TreeWatchStaging) = (_activeLod0TreeWatchStaging, _activeLod0TreeWatch);
        _activeLod0TreeWatchCount = _leafCardSliceWatchCount;

        _radialLeafCardMultiMesh.VisibleInstanceCount = cardIdx;
        if (cardIdx > 0)
        {
            GVector3 pad = new(4.0f, 4.0f, 4.0f);
            _radialLeafCardMultiMesh.CustomAabb = new Aabb(minBounds - pad, (maxBounds - minBounds) + pad * 2.0f);
            RenderingServer.MultimeshSetBuffer(_radialLeafCardMultiMesh.GetRid(), _radialLeafCardBuffer);
        }
        else
        {
            _radialLeafCardMultiMesh.CustomAabb = new Aabb(sliceCamPos, GVector3.One);
        }
    }

    private void UpdateAmethystMistUnsafe(GVector3 camPos, GVector3 sphereCenter, long fxDeadlineTicks)
    {
        if (_radialAmethystMistMultiMesh == null) return;

        if (_amethystMistDirty)
        {
            _amethystMistSliceInProgress = false;
        }

        if (!_amethystMistSliceInProgress)
        {
            if (!_amethystMistDirty && camPos.DistanceSquaredTo(_lastAmethystMistCamPos) < (3.5f * 3.5f))
            {
                return;
            }

            _lastAmethystMistCamPos = camPos;
            _amethystMistDirty = false;

            GVector3 camOffset = camPos - sphereCenter;
            float camOffsetLenSq = camOffset.LengthSquared();
            if (camOffsetLenSq < 1e-4f)
            {
                _radialAmethystMistMultiMesh.VisibleInstanceCount = 0;
                return;
            }

            float innerR = _radialHollowConfig.InnerRadius;
            float waterTableR = innerR + 0.18f;
            GVector3 camDir = camOffset / MathF.Sqrt(camOffsetLenSq);
            float absX = MathF.Abs(camDir.X);
            float absY = MathF.Abs(camDir.Y);
            float absZ = MathF.Abs(camDir.Z);

            int initDomAxis;
            float initDomSign;
            float initCamA;
            float initCamB;
            if (absX >= absY && absX >= absZ)
            {
                initDomAxis = 0;
                initDomSign = camDir.X >= 0.0f ? 1.0f : -1.0f;
                initCamA = camOffset.Y;
                initCamB = camOffset.Z;
            }
            else if (absY >= absZ)
            {
                initDomAxis = 1;
                initDomSign = camDir.Y >= 0.0f ? 1.0f : -1.0f;
                initCamA = camOffset.X;
                initCamB = camOffset.Z;
            }
            else
            {
                initDomAxis = 2;
                initDomSign = camDir.Z >= 0.0f ? 1.0f : -1.0f;
                initCamA = camOffset.X;
                initCamB = camOffset.Y;
            }

            _amethystMistSliceInProgress = true;
            _amethystMistSliceNextDa = -AmethystMistGridHalfCells;
            _amethystMistSliceNextDb = -AmethystMistGridHalfCells;
            _amethystMistSliceBaseA = (int)MathF.Floor(initCamA / AmethystMistGridCellMeters);
            _amethystMistSliceBaseB = (int)MathF.Floor(initCamB / AmethystMistGridCellMeters);
            _amethystMistSliceDomAxis = initDomAxis;
            _amethystMistSliceDomSign = initDomSign;
            _amethystMistSliceCamA = initCamA;
            _amethystMistSliceCamB = initCamB;
            _amethystMistSliceInnerR = innerR;
            _amethystMistSliceWaterTableR = waterTableR;
            _amethystMistSliceSeedSalt = _radialHollowConfig.Seed ^ 0xA3E74D19C82B510FUL;
            _amethystMistSliceCamPos = camPos;
            _amethystMistSliceSphereCenter = sphereCenter;
            _amethystMistSliceIdx = 0;
        }

        long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        double budgetMs = _radialAmethystMistMultiMesh.VisibleInstanceCount == 0 ? 0.35 : 0.16;
        long localDeadline = startTicks + (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
        long deadlineTicks = Math.Min(localDeadline, fxDeadlineTicks);

        int baseA = _amethystMistSliceBaseA;
        int baseB = _amethystMistSliceBaseB;
        int domAxis = _amethystMistSliceDomAxis;
        float domSign = _amethystMistSliceDomSign;
        float camA2 = _amethystMistSliceCamA;
        float camB2 = _amethystMistSliceCamB;
        float innerR2 = _amethystMistSliceInnerR;
        float waterTableR2 = _amethystMistSliceWaterTableR;
        ulong seedSalt = _amethystMistSliceSeedSalt;
        GVector3 sliceCamPos = _amethystMistSliceCamPos;
        GVector3 sliceSphereCenter = _amethystMistSliceSphereCenter;
        float maxDistSq = AmethystMistMaxDistanceMeters * AmethystMistMaxDistanceMeters;
        int mistIdx = _amethystMistSliceIdx;
        int cellsChecked = 0;

        for (; _amethystMistSliceNextDa <= AmethystMistGridHalfCells && mistIdx < MaxAmethystMistVolumes; _amethystMistSliceNextDa++, _amethystMistSliceNextDb = -AmethystMistGridHalfCells)
        {
            int iA = baseA + _amethystMistSliceNextDa;
            for (int dB = _amethystMistSliceNextDb; dB <= AmethystMistGridHalfCells && mistIdx < MaxAmethystMistVolumes; dB++)
            {
                if (cellsChecked > 0 && (cellsChecked & 3) == 0 &&
                    System.Diagnostics.Stopwatch.GetTimestamp() >= deadlineTicks)
                {
                    _amethystMistSliceNextDb = dB;
                    _amethystMistSliceIdx = mistIdx;
                    return;
                }
                cellsChecked++;

                int iB = baseB + dB;
                ulong h = MixAmethystMistHash(seedSalt, domAxis, domSign > 0.0f ? 1 : 0, iA, iB);
                float u0 = (h & 0xFFFFUL) / 65535.0f;
                float u1 = ((h >> 16) & 0xFFFFUL) / 65535.0f;
                float cA = (iA + 0.14f + 0.72f * u0) * AmethystMistGridCellMeters;
                float cB = (iB + 0.14f + 0.72f * u1) * AmethystMistGridCellMeters;
                float dCA = cA - camA2;
                float dCB = cB - camB2;
                if ((dCA * dCA) + (dCB * dCB) > maxDistSq) continue;

                float remSq = (innerR2 * innerR2) - (cA * cA) - (cB * cB);
                if (remSq <= 1.0f) continue;

                float u2 = ((h >> 32) & 0xFFFFUL) / 65535.0f;
                float u3 = ((h >> 48) & 0xFFFFUL) / 65535.0f;
                ulong h2 = SplitMixMist64(h ^ 0x9E3779B97F4A7C15UL);
                float u4 = (h2 & 0xFFFFUL) / 65535.0f;
                float u5 = ((h2 >> 16) & 0xFFFFUL) / 65535.0f;

                float cDom = domSign * MathF.Sqrt(remSq);
                System.Numerics.Vector3 rawOffset = domAxis switch
                {
                    0 => new System.Numerics.Vector3(cDom, cA, cB),
                    1 => new System.Numerics.Vector3(cA, cDom, cB),
                    _ => new System.Numerics.Vector3(cA, cB, cDom)
                };

                float rawLenSq = rawOffset.LengthSquared();
                if (rawLenSq < 1e-4f) continue;
                System.Numerics.Vector3 cellDir = rawOffset / MathF.Sqrt(rawLenSq);

                HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(
                    in _radialHollowConfig, cellDir, out _, out float moisture01, out _);
                if (biome != HollowBiomeKind.AmethystCrystalGrove) continue;

                float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, cellDir);
                if (localR > waterTableR2) continue;

                GVector3 groundPos = sliceSphereCenter + new GVector3(cellDir.X * localR, cellDir.Y * localR, cellDir.Z * localR);
                float distSq = groundPos.DistanceSquaredTo(sliceCamPos);
                if (distSq > maxDistSq) continue;

                float dist = MathF.Sqrt(distSq);
                float farT = Math.Clamp((dist - AmethystMistFadeStartMeters) / (AmethystMistMaxDistanceMeters - AmethystMistFadeStartMeters), 0.0f, 1.0f);
                float distFade = 1.0f - (farT * farT * (3.0f - 2.0f * farT));
                float nearFade = Math.Clamp((dist - 1.2f) / 2.2f, 0.25f, 1.0f);
                float finalDistFade = distFade * nearFade;
                if (finalDistFade <= 0.02f) continue;

                GVector3 up = new(-cellDir.X, -cellDir.Y, -cellDir.Z);
                GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
                GVector3 t1 = refFwd.Cross(up).Normalized();
                GVector3 t2 = up.Cross(t1).Normalized();

                // Layer 0: dense low-crawling ground-hugging mist suspended 0.40m–1.35m above terrain along -gDir
                float h0 = 0.40f + u2 * 0.95f;
                float r0 = 5.4f + u3 * 3.8f;
                float thick0 = 1.15f + u4 * 0.65f;
                EmitAmethystMistInstance(
                    ref mistIdx,
                    groundPos + up * h0,
                    up, t1, t2,
                    yawRad: u5 * TwoPiTrees,
                    radiusXZ: r0,
                    heightY: thick0,
                    heightNorm01: Math.Clamp((h0 - 0.3f) / 2.9f, 0.0f, 1.0f),
                    phase01: u0,
                    density01: 0.78f + 0.22f * moisture01,
                    distFade: finalDistFade,
                    hueMix01: u3);

                // Layer 1: billowing upper violet veil suspended 1.45m–3.10m above terrain along -gDir
                if (mistIdx < MaxAmethystMistVolumes && u4 > 0.22f)
                {
                    float h1 = 1.45f + u4 * 1.65f;
                    float r1 = 4.6f + u5 * 3.4f;
                    float thick1 = 1.35f + u2 * 0.75f;
                    GVector3 driftOff = t1 * ((u3 - 0.5f) * 3.2f) + t2 * ((u5 - 0.5f) * 3.2f);
                    EmitAmethystMistInstance(
                        ref mistIdx,
                        groundPos + up * h1 + driftOff,
                        up, t1, t2,
                        yawRad: (u1 + 0.37f) * TwoPiTrees,
                        radiusXZ: r1,
                        heightY: thick1,
                        heightNorm01: Math.Clamp((h1 - 0.3f) / 2.9f, 0.0f, 1.0f),
                        phase01: u1,
                        density01: 0.64f + 0.24f * moisture01,
                        distFade: finalDistFade,
                        hueMix01: Math.Clamp(u4 + 0.25f, 0.0f, 1.0f));
                }
            }
        }

        // Extra swirling mist pockets curling around nearby AmethystCrystalSpire clusters
        int activeCount = _radialActiveFloraCount;
        for (int i = 0; i < _amethystCrystalSlotCount && mistIdx < MaxAmethystMistVolumes; i++)
        {
            int slotIdx = _amethystCrystalSlots[i];
            if ((uint)slotIdx >= (uint)activeCount) continue;
            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            if (slot.State != RadialFloraHarvestState.Intact) continue;

            GVector3 rootPos = slot.SecondarySlot >= 0
                ? slot.BaseSecondaryTransform.Origin
                : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
            float distSq = rootPos.DistanceSquaredTo(sliceCamPos);
            if (distSq > maxDistSq) continue;

            float dist = MathF.Sqrt(distSq);
            float farT = Math.Clamp((dist - AmethystMistFadeStartMeters) / (AmethystMistMaxDistanceMeters - AmethystMistFadeStartMeters), 0.0f, 1.0f);
            float distFade = (1.0f - (farT * farT * (3.0f - 2.0f * farT))) * Math.Clamp((dist - 1.2f) / 2.2f, 0.25f, 1.0f);
            if (distFade <= 0.02f) continue;

            GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 t1 = refFwd.Cross(up).Normalized();
            GVector3 t2 = up.Cross(t1).Normalized();

            float hCrystal = Math.Clamp(0.65f + slot.TrunkHeight * 0.24f, 0.65f, 2.45f);
            float rCrystal = Math.Clamp(3.8f + slot.TrunkHeight * 0.45f, 4.2f, 7.8f);
            EmitAmethystMistInstance(
                ref mistIdx,
                rootPos + up * hCrystal,
                up, t1, t2,
                yawRad: slot.ColorHue01 * TwoPiTrees,
                radiusXZ: rCrystal,
                heightY: 1.45f,
                heightNorm01: Math.Clamp((hCrystal - 0.3f) / 2.9f, 0.0f, 1.0f),
                phase01: slot.ColorHue01,
                density01: 0.85f,
                distFade: distFade,
                hueMix01: 0.72f);
        }

        _amethystMistSliceInProgress = false;
        _amethystMistSliceIdx = mistIdx;
        (_amethystMistBuffer, _amethystMistStagingBuffer) = (_amethystMistStagingBuffer, _amethystMistBuffer);
        _radialAmethystMistMultiMesh.VisibleInstanceCount = mistIdx;
        if (mistIdx > 0)
        {
            RenderingServer.MultimeshSetBuffer(_radialAmethystMistMultiMesh.GetRid(), _amethystMistBuffer);
        }
    }

    private void EmitAmethystMistInstance(
        ref int mistIdx,
        GVector3 centerPos,
        GVector3 up,
        GVector3 t1,
        GVector3 t2,
        float yawRad,
        float radiusXZ,
        float heightY,
        float heightNorm01,
        float phase01,
        float density01,
        float distFade,
        float hueMix01)
    {
        if ((uint)mistIdx >= (uint)MaxAmethystMistVolumes || _radialAmethystMistMultiMesh == null) return;

        float cosY = MathF.Cos(yawRad);
        float sinY = MathF.Sin(yawRad);
        GVector3 right = (t1 * cosY + t2 * sinY).Normalized();
        GVector3 fwd = right.Cross(up).Normalized();
        Basis basis = new Basis(right, up, fwd).ScaledLocal(new GVector3(radiusXZ, heightY, radiusXZ));

        // Violet-magenta luminescence #9b4dff -> #d966ff
        GColor col = new(
            0.608f + 0.243f * hueMix01,
            0.302f + 0.098f * hueMix01,
            1.000f,
            0.52f);

        GColor customData = new(
            heightNorm01,
            phase01,
            density01,
            distFade);
        AaaGrassSystem.WriteMultiMeshInstance(_amethystMistStagingBuffer, mistIdx++, in basis, in centerPos, in col, in customData);
    }

    private static ulong MixAmethystMistHash(ulong seedSalt, int domAxis, int domSignBit, int iA, int iB)
    {
        ulong x = seedSalt;
        x ^= (ulong)(uint)(domAxis * 31 + domSignBit) * 0x9E3779B97F4A7C15UL;
        x = SplitMixMist64(x ^ (ulong)(uint)iA * 0xBF58476D1CE4E5B9UL);
        x = SplitMixMist64(x ^ (ulong)(uint)iB * 0x94D049BB133111EBUL);
        return x;
    }

    private static ulong SplitMixMist64(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private static ArrayMesh BuildAmethystMistVolumeMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 3 crossed vertical wisp planes (0, 60, 120 deg) + 1 tangent-aligned horizontal sheet
        // so low-crawling purple mist reads volumetrically from both hero eye level and overhead slopes.
        for (int p = 0; p < 3; p++)
        {
            float ang = p * (MathF.PI / 3.0f);
            float c = MathF.Cos(ang);
            float s = MathF.Sin(ang);
            GVector3 n = new(-s, 0.0f, c);
            GVector3 a = new(-c, -0.5f, -s);
            GVector3 b = new(c, -0.5f, s);
            GVector3 d = new(-c, 0.5f, -s);
            GVector3 e = new(c, 0.5f, s);

            EmitTriCwUv(st, a, d, e, n, n, n, Colors.White, Colors.White, Colors.White,
                new GVector2(0f, 0f), new GVector2(0f, 1f), new GVector2(1f, 1f));
            EmitTriCwUv(st, a, e, b, n, n, n, Colors.White, Colors.White, Colors.White,
                new GVector2(0f, 0f), new GVector2(1f, 1f), new GVector2(1f, 0f));
        }

        // Tangent-aligned horizontal mist sheet at local y = 0.0
        GVector3 hN = GVector3.Up;
        GVector3 hA = new(-1.0f, 0.0f, -1.0f);
        GVector3 hB = new(1.0f, 0.0f, -1.0f);
        GVector3 hC = new(1.0f, 0.0f, 1.0f);
        GVector3 hD = new(-1.0f, 0.0f, 1.0f);
        GColor hCol = new(1.0f, 1.0f, 1.0f, 0.78f);
        EmitTriCwUv(st, hA, hB, hC, hN, hN, hN, hCol, hCol, hCol,
            new GVector2(0f, 0f), new GVector2(1f, 0f), new GVector2(1f, 1f));
        EmitTriCwUv(st, hA, hC, hD, hN, hN, hN, hCol, hCol, hCol,
            new GVector2(0f, 0f), new GVector2(1f, 1f), new GVector2(0f, 1f));

        return st.Commit();
    }
}
