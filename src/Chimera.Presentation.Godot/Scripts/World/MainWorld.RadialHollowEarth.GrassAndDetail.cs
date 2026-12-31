using System;
using Chimera.Core.Common;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Sprints C &amp; D + AAA Grass Breakthrough foreground ground detail &amp; understory clusters for Radial Hollow Earth:
/// 3-tier Ghost of Tsushima + Horizon Forbidden West curved-blade grass clumps (LOD0 6,144 / LOD1 4,096 / LOD2 3,072)
/// with tangent-frame world-snapped grid hashing, ZERO dirt clumps under grass, Andean volcanic cushion rosettes,
/// base-clustered peyote/barrel cacti, understory mini mushrooms, and glowing pulsating drop pods. Zero steady-state GC.
/// </summary>
public partial class MainWorld
{
    private const int MaxGroundDetailInstances = 2048;
    private const int MaxVolcanicRosetteInstances = 1024;
    private const int MaxUnderstoryClusterInstances = 4096;
    private const float RosetteGridCellMeters = 2.6f;
    private const int RosetteGridHalfCells = 20;
    private const float RosetteMaxDistanceMeters = 54.0f;

    private MultiMesh? _radialGrassLod0Mm;
    private MultiMeshInstance3D? _radialGrassLod0Inst;
    private ShaderMaterial? _radialGrassLod0Mat;
    private MultiMesh? _radialGrassLod1Mm;
    private MultiMeshInstance3D? _radialGrassLod1Inst;
    private ShaderMaterial? _radialGrassLod1Mat;
    private MultiMesh? _radialGrassLod2Mm;
    private MultiMeshInstance3D? _radialGrassLod2Inst;
    private ShaderMaterial? _radialGrassLod2Mat;

    private MultiMesh? _radialGroundDetailMultiMesh;
    private MultiMeshInstance3D? _radialGroundDetailMultiMeshInst;
    private ShaderMaterial? _radialGroundDetailMaterial;
    private MultiMesh? _radialVolcanicRosetteMultiMesh;
    private MultiMeshInstance3D? _radialVolcanicRosetteMultiMeshInst;
    private MultiMesh? _radialRootMoundMultiMesh;
    private MultiMeshInstance3D? _radialRootMoundMultiMeshInst;
    private MultiMesh? _radialSmallCactiMultiMesh;
    private MultiMeshInstance3D? _radialSmallCactiMultiMeshInst;
    private MultiMesh? _radialSmallMushroomsMultiMesh;
    private MultiMeshInstance3D? _radialSmallMushroomsMultiMeshInst;
    private MultiMesh? _radialDropPodMultiMesh;
    private MultiMeshInstance3D? _radialDropPodMultiMeshInst;
    private ShaderMaterial? _radialDropPodMaterial;

    private int _radialGrassLastBaseX0 = int.MinValue;
    private int _radialGrassLastBaseY0 = int.MinValue;
    private int _radialGrassLastBaseZ0 = int.MinValue;
    private bool _radialGrassDirty0 = true;
    private readonly float[] _radialGrassBuf0 = new float[AaaGrassSystem.Lod0InstanceCapacity * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private int _radialGrassLastBaseX1 = int.MinValue;
    private int _radialGrassLastBaseY1 = int.MinValue;
    private int _radialGrassLastBaseZ1 = int.MinValue;
    private bool _radialGrassDirty1 = true;
    private readonly float[] _radialGrassBuf1 = new float[AaaGrassSystem.Lod1InstanceCapacity * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private int _radialGrassLastBaseX2 = int.MinValue;
    private int _radialGrassLastBaseY2 = int.MinValue;
    private int _radialGrassLastBaseZ2 = int.MinValue;
    private bool _radialGrassDirty2 = true;
    private readonly float[] _radialGrassBuf2 = new float[AaaGrassSystem.Lod2InstanceCapacity * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private GVector3 _lastRosetteCamPos;
    private bool _grassAndDetailDirty = true;

    private sealed class RadialGrassRingSliceState
    {
        public bool InProgress;
        public int NextDa;
        public int BaseA;
        public int BaseB;
        public int HalfCells;
        public int DomAxis;
        public float DomSign;
        public float InnerR;
        public float WaterTableR;
        public float CellMeters;
        public float MinDist;
        public float MaxDist;
        public int MaxCapacity;
        public ulong SeedSalt;
        public GVector3 CamPos;
        public GVector3 SphereCenter;
        public int GrassIdx;
        public GVector3 MinBounds;
        public GVector3 MaxBounds;
        public readonly float[] StagingBuffer;

        public RadialGrassRingSliceState(int capacity)
        {
            StagingBuffer = new float[capacity * AaaGrassSystem.MultiMeshFloatsPerInstance];
        }
    }

    private readonly RadialGrassRingSliceState _radialRingSlice0 = new(AaaGrassSystem.Lod0InstanceCapacity);
    private readonly RadialGrassRingSliceState _radialRingSlice1 = new(AaaGrassSystem.Lod1InstanceCapacity);
    private readonly RadialGrassRingSliceState _radialRingSlice2 = new(AaaGrassSystem.Lod2InstanceCapacity);

    private void EnsureGrassAndDetailLayersInitialized(GVector3 sphereCenter)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;

        _radialGrassLod0Mat ??= AaaGrassSystem.CreateAaaGrassShaderMaterial(
            isRadial: true,
            sphereCenter,
            AaaGrassSystem.Lod0MinDistMeters,
            AaaGrassSystem.Lod0MaxDistMeters,
            AaaGrassSystem.Lod0FadeInMeters,
            AaaGrassSystem.Lod0FadeOutMeters);
        _radialGrassLod1Mat ??= AaaGrassSystem.CreateAaaGrassShaderMaterial(
            isRadial: true,
            sphereCenter,
            AaaGrassSystem.Lod1MinDistMeters,
            AaaGrassSystem.Lod1MaxDistMeters,
            AaaGrassSystem.Lod1FadeInMeters,
            AaaGrassSystem.Lod1FadeOutMeters);
        _radialGrassLod2Mat ??= AaaGrassSystem.CreateAaaGrassShaderMaterial(
            isRadial: true,
            sphereCenter,
            AaaGrassSystem.Lod2MinDistMeters,
            AaaGrassSystem.Lod2MaxDistMeters,
            AaaGrassSystem.Lod2FadeInMeters,
            AaaGrassSystem.Lod2FadeOutMeters);

        _radialGrassLod0Mat.SetShaderParameter(AaaGrassSystem.UniformSphereCenter, sphereCenter);
        _radialGrassLod1Mat.SetShaderParameter(AaaGrassSystem.UniformSphereCenter, sphereCenter);
        _radialGrassLod2Mat.SetShaderParameter(AaaGrassSystem.UniformSphereCenter, sphereCenter);

        _radialGroundDetailMaterial ??= CreateRadialGroundDetailShaderMaterial(sphereCenter);
        _radialDropPodMaterial ??= CreateRadialDropPodShaderMaterial(sphereCenter);

        if (_radialGrassLod0Inst == null || !IsInstanceValid(_radialGrassLod0Inst))
        {
            (_radialGrassLod0Mm, _radialGrassLod0Inst) = CreateRadialFloraLayer(
                "RadialAaaGrassLod0",
                AaaGrassSystem.Lod0InstanceCapacity,
                AaaGrassSystem.BuildGrassLod0ClumpMesh(),
                _radialGrassLod0Mat,
                useCustomData: true);
            _radialGrassLod0Inst.ExtraCullMargin = 24.0f;
        }

        if (_radialGrassLod1Inst == null || !IsInstanceValid(_radialGrassLod1Inst))
        {
            (_radialGrassLod1Mm, _radialGrassLod1Inst) = CreateRadialFloraLayer(
                "RadialAaaGrassLod1",
                AaaGrassSystem.Lod1InstanceCapacity,
                AaaGrassSystem.BuildGrassLod1ClumpMesh(),
                _radialGrassLod1Mat,
                useCustomData: true);
            _radialGrassLod1Inst.ExtraCullMargin = 24.0f;
        }

        if (_radialGrassLod2Inst == null || !IsInstanceValid(_radialGrassLod2Inst))
        {
            (_radialGrassLod2Mm, _radialGrassLod2Inst) = CreateRadialFloraLayer(
                "RadialAaaGrassLod2",
                AaaGrassSystem.Lod2InstanceCapacity,
                AaaGrassSystem.BuildGrassLod2ClumpMesh(),
                _radialGrassLod2Mat,
                useCustomData: true);
            _radialGrassLod2Inst.ExtraCullMargin = 24.0f;
        }

        if (_radialGroundDetailMultiMeshInst == null || !IsInstanceValid(_radialGroundDetailMultiMeshInst))
        {
            (_radialGroundDetailMultiMesh, _radialGroundDetailMultiMeshInst) = CreateRadialFloraLayer(
                "RadialGroundPebblesAndLitter", MaxGroundDetailInstances, BuildGroundDetailAndRootMoundMesh(), _radialGroundDetailMaterial);
            _radialGroundDetailMultiMeshInst.Visible = false;
        }

        if (_radialVolcanicRosetteMultiMeshInst == null || !IsInstanceValid(_radialVolcanicRosetteMultiMeshInst))
            (_radialVolcanicRosetteMultiMesh, _radialVolcanicRosetteMultiMeshInst) = CreateRadialFloraLayer(
                "RadialVolcanicCushionRosettes", MaxVolcanicRosetteInstances, BuildVolcanicCushionRosetteMesh(), CreateUpgradedRadialFernShaderMaterialV2(sphereCenter));

        if (_radialRootMoundMultiMeshInst == null || !IsInstanceValid(_radialRootMoundMultiMeshInst))
            (_radialRootMoundMultiMesh, _radialRootMoundMultiMeshInst) = CreateRadialFloraLayer(
                "RadialFloraRootSoilMounds", MaxUnderstoryClusterInstances, BuildGroundDetailAndRootMoundMesh(), _radialGroundDetailMaterial);

        if (_radialSmallCactiMultiMeshInst == null || !IsInstanceValid(_radialSmallCactiMultiMeshInst))
            (_radialSmallCactiMultiMesh, _radialSmallCactiMultiMeshInst) = CreateRadialFloraLayer(
                "RadialPeyoteBarrelCacti", MaxUnderstoryClusterInstances, BuildPeyoteOrnateBarrelMesh(), CreateUpgradedRadialCactusShaderMaterialV2(sphereCenter));

        if (_radialSmallMushroomsMultiMeshInst == null || !IsInstanceValid(_radialSmallMushroomsMultiMeshInst))
            (_radialSmallMushroomsMultiMesh, _radialSmallMushroomsMultiMeshInst) = CreateRadialFloraLayer(
                "RadialUnderstoryMushrooms", MaxUnderstoryClusterInstances, BuildFlutedMushroomCapMesh(), CreateRadialMushroomShaderMaterialV2(sphereCenter));

        if (_radialDropPodMultiMeshInst == null || !IsInstanceValid(_radialDropPodMultiMeshInst))
            (_radialDropPodMultiMesh, _radialDropPodMultiMeshInst) = CreateRadialFloraLayer(
                "RadialGlowingDropPods", MaxUnderstoryClusterInstances, BuildGlowingDropPodMesh(), _radialDropPodMaterial);
    }

    private const float RadialFloraMinSlopeDot = 0.72f;
    private const float RadialWaterSurfaceOffsetMeters = 0.35f;

    private static bool EvaluateRadialTerrainSurfaceAndNormal(
        in HollowSphereConfig config,
        GVector3 sphereCenter,
        SVector3 radialDir,
        out float surfR,
        out GVector3 surfPos,
        out GVector3 radialUp,
        out GVector3 terrainNormal,
        out float slopeDot,
        VoxelWorld? world = null)
    {
        surfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, radialDir);
        surfPos = sphereCenter + new GVector3(radialDir.X, radialDir.Y, radialDir.Z) * surfR;
        radialUp = new GVector3(-radialDir.X, -radialDir.Y, -radialDir.Z);

        // Verify solid ground via EvaluateSdf (prevents floating grass/flora over cave-arch voids & buried inside arch crowns)
        SVector3 sCenter = config.SphereCenter;
        SVector3 probeSub = sCenter + (radialDir * (surfR + 0.65f));
        SVector3 probeSubDeep = sCenter + (radialDir * (surfR + 1.50f));
        SVector3 probeAir = sCenter + (radialDir * (surfR - 1.10f));
        if (HollowSphereGenerator.EvaluateSdf(probeSub, in config) > -0.10f ||
            HollowSphereGenerator.EvaluateSdf(probeSubDeep, in config) > -0.10f ||
            HollowSphereGenerator.EvaluateSdf(probeAir, in config) <= 0.05f)
        {
            terrainNormal = radialUp;
            slopeDot = 0.0f;
            return false;
        }

        // Also verify VoxelWorld solidity when a loaded chunk is available (handles mined pits & carved arch mouths)
        if (world != null)
        {
            int wxSub = (int)MathF.Floor(probeSub.X);
            int wySub = (int)MathF.Floor(probeSub.Y);
            int wzSub = (int)MathF.Floor(probeSub.Z);
            ChunkCoord ccSub = VoxelWorld.WorldToChunk(wxSub, wySub, wzSub, out int lxSub, out int lySub, out int lzSub);
            if (world.TryGetChunk(ccSub, out VoxelChunk? chunkSub) && !chunkSub.GetVoxel(lxSub, lySub, lzSub).IsSolid)
            {
                int wxDeep = (int)MathF.Floor(probeSubDeep.X);
                int wyDeep = (int)MathF.Floor(probeSubDeep.Y);
                int wzDeep = (int)MathF.Floor(probeSubDeep.Z);
                ChunkCoord ccDeep = VoxelWorld.WorldToChunk(wxDeep, wyDeep, wzDeep, out int lxDeep, out int lyDeep, out int lzDeep);
                if (!world.TryGetChunk(ccDeep, out VoxelChunk? chunkDeep) || !chunkDeep.GetVoxel(lxDeep, lyDeep, lzDeep).IsSolid)
                {
                    terrainNormal = radialUp;
                    slopeDot = 0.0f;
                    return false;
                }
            }
        }

        SVector3 refAx = MathF.Abs(radialDir.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
        SVector3 tanA = SVector3.Normalize(SVector3.Cross(refAx, radialDir));
        SVector3 tanB = SVector3.Cross(radialDir, tanA);
        float angStep = 1.0f / MathF.Max(16.0f, surfR);

        float rPosA = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize(radialDir + tanA * angStep));
        float rNegA = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize(radialDir - tanA * angStep));
        float rPosB = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize(radialDir + tanB * angStep));
        float rNegB = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, SVector3.Normalize(radialDir - tanB * angStep));

        // Smaller radius = higher inward elevation along radialUp = -radialDir
        float gradA = -(rPosA - rNegA) * 0.5f;
        float gradB = -(rPosB - rNegB) * 0.5f;
        GVector3 gTanA = new(tanA.X, tanA.Y, tanA.Z);
        GVector3 gTanB = new(tanB.X, tanB.Y, tanB.Z);
        terrainNormal = (radialUp - gTanA * gradA - gTanB * gradB).Normalized();

        float centralDot = terrainNormal.Dot(radialUp);
        float maxOneSided = MathF.Max(
            MathF.Max(MathF.Abs(rPosA - surfR), MathF.Abs(rNegA - surfR)),
            MathF.Max(MathF.Abs(rPosB - surfR), MathF.Abs(rNegB - surfR)));
        float oneSidedDot = 1.0f / MathF.Sqrt(1.0f + (maxOneSided * maxOneSided));
        slopeDot = MathF.Min(centralDot, oneSidedDot);
        return true;
    }

    private void PopulateRadialUnderstoryClustersUnsafe(GVector3 sphereCenter, float innerR)
    {
        if (_radialFloraField == null || _radialHollowRoot == null) return;
        EnsureGrassAndDetailLayersInitialized(sphereCenter);
        _grassAndDetailDirty = true;

        float waterTableR = innerR + RadialWaterSurfaceOffsetMeters;
        var trees = _radialFloraField.AllTrees;
        int moundIdx = 0, smallCactiIdx = 0, smallMushIdx = 0, podIdx = 0;

        for (int i = 0; i < trees.Length; i++)
        {
            ref readonly RadialTreeInstance t = ref trees[i];
            GVector3 up = new(t.UpDirection.X, t.UpDirection.Y, t.UpDirection.Z);
            if (up.LengthSquared() < 1e-6f) continue;
            up = up.Normalized();
            GVector3 rootPos = new(t.RootPosition.X, t.RootPosition.Y, t.RootPosition.Z);
            GVector3 fwd = new(t.ForwardDirection.X, t.ForwardDirection.Y, t.ForwardDirection.Z);
            GVector3 right = fwd.Cross(up);
            if (right.LengthSquared() < 1e-6f) right = up.Cross(MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Right);
            right = right.Normalized();
            GVector3 orthoFwd = right.Cross(up).Normalized();
            ulong h = SplitMixMist64((ulong)(i + 1) * 0x9E3779B97F4A7C15UL ^ _radialHollowConfig.Seed);

            // Natural ground-join soil mound / root flare collar ONLY under larger single flora (not small ferns or grass)
            bool wantsRootMound = t.Archetype is RadialFloraArchetype.MegafaunaHomeTree
                or RadialFloraArchetype.GiantRedwoodSpire
                or RadialFloraArchetype.AlpineConiferPine
                or RadialFloraArchetype.SpiralJunglePalm
                or RadialFloraArchetype.MesaSaguaroCactus
                or RadialFloraArchetype.BioluminescentMushroom;
            if (wantsRootMound && moundIdx < MaxUnderstoryClusterInstances)
            {
                SVector3 rootOff = new(rootPos.X - sphereCenter.X, rootPos.Y - sphereCenter.Y, rootPos.Z - sphereCenter.Z);
                if (rootOff.LengthSquared() > 1e-4f)
                {
                    SVector3 rootDir = SVector3.Normalize(rootOff);
                    if (EvaluateRadialTerrainSurfaceAndNormal(
                        in _radialHollowConfig,
                        sphereCenter,
                        rootDir,
                        out float rootSurfR,
                        out GVector3 rootSurfPos,
                        out GVector3 rootRadialUp,
                        out GVector3 rootNormal,
                        out float rootSlopeDot) &&
                        rootSurfR <= waterTableR - 0.15f &&
                        rootSlopeDot >= RadialFloraMinSlopeDot)
                    {
                        float mr = Math.Clamp(MathF.Max(t.TrunkRadiusMeters * 2.1f, 0.55f), 0.50f, 2.2f);
                        float slopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (rootSlopeDot * rootSlopeDot))) / MathF.Max(0.1f, rootSlopeDot);
                        GVector3 mUp = (rootRadialUp + rootNormal).Normalized();
                        GVector3 mRight = (right - mUp * right.Dot(mUp));
                        mRight = mRight.LengthSquared() > 1e-6f ? mRight.Normalized() : mUp.Cross(MathF.Abs(mUp.Y) < 0.9f ? GVector3.Up : GVector3.Right).Normalized();
                        GVector3 mFwd = mRight.Cross(mUp).Normalized();
                        Basis mb = new Basis(mRight, mUp, mFwd).ScaledLocal(new GVector3(mr, mr * 0.42f, mr));
                        _radialRootMoundMultiMesh!.SetInstanceTransform(moundIdx, new Transform3D(mb, rootSurfPos - mUp * (0.08f + mr * 0.32f * slopeTan)));
                        GColor mCol = t.Archetype == RadialFloraArchetype.MesaSaguaroCactus
                            ? new GColor(0.62f, 0.34f, 0.16f)
                            : new GColor(0.18f, 0.14f, 0.09f);
                        _radialRootMoundMultiMesh.SetInstanceColor(moundIdx++, mCol);
                    }
                }
            }

            if (t.Archetype == RadialFloraArchetype.MesaSaguaroCactus)
            {
                int clusterCount = 2 + (int)(h & 1UL);
                for (int c = 0; c < clusterCount && smallCactiIdx < MaxUnderstoryClusterInstances; c++)
                {
                    ulong ch = SplitMixMist64(h ^ ((ulong)c * 0x517CC1B727220A95UL));
                    float ang = ((ch & 0xFFFFUL) / 65535.0f) * TwoPiTrees;
                    float dist = 0.85f + (((ch >> 16) & 0xFFFFUL) / 65535.0f) * 1.45f;
                    float sc = 0.42f + (((ch >> 32) & 0xFFFFUL) / 65535.0f) * 0.52f;
                    GVector3 cand = rootPos + (right * MathF.Cos(ang) + orthoFwd * MathF.Sin(ang)) * dist;
                    SVector3 candOff = new(cand.X - sphereCenter.X, cand.Y - sphereCenter.Y, cand.Z - sphereCenter.Z);
                    if (candOff.LengthSquared() < 1e-4f) continue;
                    SVector3 cDir = SVector3.Normalize(candOff);
                    if (!EvaluateRadialTerrainSurfaceAndNormal(
                        in _radialHollowConfig,
                        sphereCenter,
                        cDir,
                        out float surfR,
                        out GVector3 cPos,
                        out GVector3 cUp,
                        out GVector3 cNormal,
                        out float slopeDot)) continue;

                    if (surfR > waterTableR - 0.15f || slopeDot < RadialFloraMinSlopeDot) continue;

                    float slopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (slopeDot * slopeDot))) / MathF.Max(0.1f, slopeDot);
                    GVector3 cAlignUp = (cUp + cNormal * 0.5f).Normalized();
                    GVector3 cRight = (right - cAlignUp * right.Dot(cAlignUp));
                    cRight = cRight.LengthSquared() > 1e-6f ? cRight.Normalized() : cAlignUp.Cross(MathF.Abs(cAlignUp.Y) < 0.9f ? GVector3.Up : GVector3.Right).Normalized();
                    GVector3 cFwd = cRight.Cross(cAlignUp).Normalized();
                    Basis cb = new Basis(cRight, cAlignUp, cFwd).ScaledLocal(new GVector3(sc, sc * 0.92f, sc));
                    _radialSmallCactiMultiMesh!.SetInstanceTransform(smallCactiIdx, new Transform3D(cb, cPos - cAlignUp * ((0.06f + 0.28f * slopeTan) * sc)));
                    _radialSmallCactiMultiMesh.SetInstanceColor(smallCactiIdx++, new GColor(0.24f, 0.52f, 0.24f));
                }
            }
            else if (t.Archetype == RadialFloraArchetype.BioluminescentMushroom)
            {
                int miniCount = 3 + (int)(h & 1UL);
                for (int m = 0; m < miniCount && smallMushIdx < MaxUnderstoryClusterInstances; m++)
                {
                    ulong mh = SplitMixMist64(h ^ ((ulong)m * 0x94D049BB133111EBUL));
                    float ang = ((mh & 0xFFFFUL) / 65535.0f) * TwoPiTrees;
                    float dist = 0.55f + (((mh >> 16) & 0xFFFFUL) / 65535.0f) * MathF.Max(0.8f, t.CanopyRadiusMeters * 0.85f);
                    float ms = 0.28f + (((mh >> 32) & 0xFFFFUL) / 65535.0f) * 0.42f;
                    GVector3 cand = rootPos + (right * MathF.Cos(ang) + orthoFwd * MathF.Sin(ang)) * dist;
                    SVector3 candOff = new(cand.X - sphereCenter.X, cand.Y - sphereCenter.Y, cand.Z - sphereCenter.Z);
                    if (candOff.LengthSquared() < 1e-4f) continue;
                    SVector3 mDir = SVector3.Normalize(candOff);
                    if (!EvaluateRadialTerrainSurfaceAndNormal(
                        in _radialHollowConfig,
                        sphereCenter,
                        mDir,
                        out float surfR,
                        out GVector3 mSurfPos,
                        out GVector3 mRadialUp,
                        out GVector3 mNormal,
                        out float slopeDot)) continue;

                    if (surfR > waterTableR - 0.10f || slopeDot < RadialFloraMinSlopeDot) continue;

                    GVector3 mUp = (mRadialUp + mNormal).Normalized();
                    GVector3 mRight = (right - mUp * right.Dot(mUp));
                    mRight = mRight.LengthSquared() > 1e-6f ? mRight.Normalized() : mUp.Cross(MathF.Abs(mUp.Y) < 0.9f ? GVector3.Up : GVector3.Right).Normalized();
                    GVector3 mFwd = mRight.Cross(mUp).Normalized();
                    GVector3 mPos = mSurfPos + mUp * (ms * 0.18f);
                    Basis mb = new Basis(mRight, mUp, mFwd).ScaledLocal(new GVector3(ms, ms * 0.58f, ms));
                    _radialSmallMushroomsMultiMesh!.SetInstanceTransform(smallMushIdx, new Transform3D(mb, mPos));
                    _radialSmallMushroomsMultiMesh.SetInstanceColor(smallMushIdx++, t.ColorHue01 > 0.65f ? new GColor(0.76f, 0.28f, 0.96f) : new GColor(0.14f, 0.82f, 0.94f));
                }
                for (int d = 0; d < 2 && podIdx < MaxUnderstoryClusterInstances; d++)
                {
                    ulong dh = SplitMixMist64(h ^ ((ulong)(d + 7) * 0xBF58476D1CE4E5B9UL));
                    float ang = ((dh & 0xFFFFUL) / 65535.0f) * TwoPiTrees;
                    float rimR = Math.Clamp(t.CanopyRadiusMeters * 0.65f, 0.45f, 1.45f);
                    GVector3 pPos = rootPos + up * (t.HeightMeters * 0.72f) + (right * MathF.Cos(ang) + orthoFwd * MathF.Sin(ang)) * rimR;
                    float ps = 0.55f + (((dh >> 16) & 0xFFFFUL) / 65535.0f) * 0.55f;
                    _radialDropPodMultiMesh!.SetInstanceTransform(podIdx, new Transform3D(new Basis(right, up, orthoFwd).ScaledLocal(new GVector3(ps, ps, ps)), pPos));
                    _radialDropPodMultiMesh.SetInstanceColor(podIdx++, new GColor(0.32f, 0.96f, 0.88f));
                }
            }
            else if (t.Archetype == RadialFloraArchetype.TropicalFernCluster && podIdx < MaxUnderstoryClusterInstances && (h & 3UL) == 0UL)
            {
                float ang = ((h & 0xFFFFUL) / 65535.0f) * TwoPiTrees;
                float dist = Math.Clamp(t.CanopyRadiusMeters * 0.72f, 0.35f, 2.2f);
                GVector3 pPos = rootPos + up * Math.Clamp(t.HeightMeters * 0.52f, 0.32f, 2.8f) + (right * MathF.Cos(ang) + orthoFwd * MathF.Sin(ang)) * dist;
                float ps = Math.Clamp(0.45f + t.HeightMeters * 0.14f, 0.45f, 1.05f);
                _radialDropPodMultiMesh!.SetInstanceTransform(podIdx, new Transform3D(new Basis(right, up, orthoFwd).ScaledLocal(new GVector3(ps, ps, ps)), pPos));
                _radialDropPodMultiMesh.SetInstanceColor(podIdx++, new GColor(0.55f, 0.98f, 0.42f));
            }
        }

        _radialRootMoundMultiMesh!.VisibleInstanceCount = moundIdx;
        _radialSmallCactiMultiMesh!.VisibleInstanceCount = smallCactiIdx;
        _radialSmallMushroomsMultiMesh!.VisibleInstanceCount = smallMushIdx;
        _radialDropPodMultiMesh!.VisibleInstanceCount = podIdx;
    }

    private void UpdateRadialGrassAndDetailUnsafe(GVector3 camPos, GVector3 sphereCenter)
    {
        SetOverworldAaaGrassVisible(false);
        EnsureGrassAndDetailLayersInitialized(sphereCenter);
        if (_radialGrassLod0Mm == null || _radialGrassLod1Mm == null || _radialGrassLod2Mm == null) return;

        // Always keep dirt clumps strictly zeroed/hidden under grass
        if (_radialGroundDetailMultiMesh != null) _radialGroundDetailMultiMesh.VisibleInstanceCount = 0;
        if (_radialGroundDetailMultiMeshInst != null && IsInstanceValid(_radialGroundDetailMultiMeshInst))
            _radialGroundDetailMultiMeshInst.Visible = false;

        // Update dynamic shader uniforms every frame (weather wind, time, player, velocity wake, mount/crab & actor2 touch-bending)
        float simTime = _radialHollowSnapshot.LastTick * SimulationConstants.FixedMicroDeltaTime;
        GVector3 playerPos = _cameraController?.HeroPosition ?? new GVector3(
            _radialHollowSnapshot.PlayerBody.Position.X,
            _radialHollowSnapshot.PlayerBody.Position.Y,
            _radialHollowSnapshot.PlayerBody.Position.Z);
        GVector3 playerVel = _cameraController != null
            ? _cameraController.HeroVelocity
            : new GVector3(
                _radialHollowSnapshot.PlayerBody.Velocity.X,
                _radialHollowSnapshot.PlayerBody.Velocity.Y,
                _radialHollowSnapshot.PlayerBody.Velocity.Z);

        GVector3 mountPos = (_radialFlyingMountNode != null && IsInstanceValid(_radialFlyingMountNode) && _radialFlyingMountNode.Visible)
            ? _radialFlyingMountNode.Position
            : new GVector3(0.0f, -100000.0f, 0.0f);
        float mountRadius = 2.20f;
        GVector3 actorPos2 = ResolveNearestRadialActor2Pos(playerPos);

        ResolveRadialWorldWind(out GVector2 windDir, out float windStrength);

        UpdateRadialAaaGrassUniforms(_radialGrassLod0Mat, sphereCenter, simTime, windDir, windStrength, playerPos, playerVel, mountPos, mountRadius, actorPos2);
        UpdateRadialAaaGrassUniforms(_radialGrassLod1Mat, sphereCenter, simTime, windDir, windStrength, playerPos, playerVel, mountPos, mountRadius, actorPos2);
        UpdateRadialAaaGrassUniforms(_radialGrassLod2Mat, sphereCenter, simTime, windDir, windStrength, playerPos, playerVel, mountPos, mountRadius, actorPos2);

        GVector3 camOff = camPos - sphereCenter;
        float lenSq = camOff.LengthSquared();
        if (lenSq < 1e-4f) return;

        GVector3 camDir = camOff / MathF.Sqrt(lenSq);
        float ax = MathF.Abs(camDir.X), ay = MathF.Abs(camDir.Y), az = MathF.Abs(camDir.Z);
        int domAxis = (ax >= ay && ax >= az) ? 0 : (ay >= az ? 1 : 2);
        int domSignBit = (domAxis == 0 ? camDir.X : (domAxis == 1 ? camDir.Y : camDir.Z)) >= 0.0f ? 1 : 0;
        float domSign = domSignBit == 1 ? 1.0f : -1.0f;
        float camA = domAxis == 0 ? camOff.Y : camOff.X;
        float camB = domAxis == 2 ? camOff.Y : camOff.Z;

        ulong seedSalt = _radialHollowConfig.Seed ^ 0xD1B54A32D192ED03UL;
        float innerR = _radialHollowConfig.InnerRadius;
        float waterTableR = innerR + 0.35f;

        if (_grassAndDetailDirty)
        {
            _radialGrassDirty0 = true;
            _radialGrassDirty1 = true;
            _radialGrassDirty2 = true;
        }

        CheckRadialRingMoved(camOff, AaaGrassSystem.Lod0CellMeters, ref _radialGrassLastBaseX0, ref _radialGrassLastBaseY0, ref _radialGrassLastBaseZ0, ref _radialGrassDirty0);
        CheckRadialRingMoved(camOff, AaaGrassSystem.Lod1CellMeters, ref _radialGrassLastBaseX1, ref _radialGrassLastBaseY1, ref _radialGrassLastBaseZ1, ref _radialGrassDirty1);
        CheckRadialRingMoved(camOff, AaaGrassSystem.Lod2CellMeters, ref _radialGrassLastBaseX2, ref _radialGrassLastBaseY2, ref _radialGrassLastBaseZ2, ref _radialGrassDirty2);

        // Time-budgeted / row-sliced ring rebuilds (<= 1.1ms/frame steady state)
        if (_radialGrassDirty0 && !_radialRingSlice0.InProgress)
        {
            _radialGrassDirty0 = false;
            BeginRadialGrassRingSlice(
                _radialRingSlice0,
                camPos, sphereCenter, innerR, waterTableR,
                domAxis, domSign, camA, camB,
                AaaGrassSystem.Lod0CellMeters, AaaGrassSystem.Lod0HalfCells,
                AaaGrassSystem.Lod0MinDistMeters, AaaGrassSystem.Lod0MaxDistMeters,
                AaaGrassSystem.Lod0InstanceCapacity,
                seedSalt ^ 0x1A2B3C4D5E6F7788UL);
        }
        else if (_radialGrassDirty1 && !_radialRingSlice1.InProgress)
        {
            _radialGrassDirty1 = false;
            BeginRadialGrassRingSlice(
                _radialRingSlice1,
                camPos, sphereCenter, innerR, waterTableR,
                domAxis, domSign, camA, camB,
                AaaGrassSystem.Lod1CellMeters, AaaGrassSystem.Lod1HalfCells,
                AaaGrassSystem.Lod1MinDistMeters, AaaGrassSystem.Lod1MaxDistMeters,
                AaaGrassSystem.Lod1InstanceCapacity,
                seedSalt ^ 0x2B3C4D5E6F778899UL);
        }
        else if (_radialGrassDirty2 && !_radialRingSlice2.InProgress)
        {
            _radialGrassDirty2 = false;
            BeginRadialGrassRingSlice(
                _radialRingSlice2,
                camPos, sphereCenter, innerR, waterTableR,
                domAxis, domSign, camA, camB,
                AaaGrassSystem.Lod2CellMeters, AaaGrassSystem.Lod2HalfCells,
                AaaGrassSystem.Lod2MinDistMeters, AaaGrassSystem.Lod2MaxDistMeters,
                AaaGrassSystem.Lod2InstanceCapacity,
                seedSalt ^ 0x3C4D5E6F778899AAUL);
        }

        if (_radialRingSlice0.InProgress)
        {
            StepRadialGrassRingSlice(_radialGrassLod0Mm, _radialGrassBuf0, _radialRingSlice0);
        }
        else if (_radialRingSlice1.InProgress)
        {
            StepRadialGrassRingSlice(_radialGrassLod1Mm, _radialGrassBuf1, _radialRingSlice1);
        }
        else if (_radialRingSlice2.InProgress)
        {
            StepRadialGrassRingSlice(_radialGrassLod2Mm, _radialGrassBuf2, _radialRingSlice2);
        }

        if (_radialVolcanicRosetteMultiMesh != null &&
            (_grassAndDetailDirty || camPos.DistanceSquaredTo(_lastRosetteCamPos) >= (3.2f * 3.2f)))
        {
            _lastRosetteCamPos = camPos;
            UpdateRadialVolcanicRosettesUnsafe(camPos, sphereCenter, innerR, waterTableR, domAxis, domSignBit, domSign, camA, camB, seedSalt);
        }

        _grassAndDetailDirty = false;
    }

    private void ResolveRadialWorldWind(out GVector2 windDir, out float windStrength)
    {
        windDir = new GVector2(0.85f, 0.52f);
        windStrength = 0.85f;

        if (_snapshotBuffer != null)
        {
            var env = _snapshotBuffer.Current.Environment;
            GVector2 w = new(env.WindVelocityX, env.WindVelocityZ);
            float wLenSq = w.LengthSquared();
            if (wLenSq > 1e-4f)
            {
                float wLen = MathF.Sqrt(wLenSq);
                windDir = w / wLen;
                windStrength = Math.Clamp(0.45f + wLen * 0.10f, 0.55f, 1.85f);
            }
        }
        else if (_weatherEngine != null)
        {
            ref readonly var cell = ref _weatherEngine.GetCell(8, 8);
            GVector2 w = new(cell.WindSpeedX, cell.WindSpeedZ);
            float wLenSq = w.LengthSquared();
            if (wLenSq > 1e-4f)
            {
                float wLen = MathF.Sqrt(wLenSq);
                windDir = w / wLen;
                windStrength = Math.Clamp(0.45f + wLen * 0.10f, 0.55f, 1.85f);
            }
        }

        // Modulate gently by DragonSun thermal convection without spinning wind direction endlessly
        float sunDrive = MathF.Max(0.0f, _radialHollowSnapshot.PlayerSun.SunDot);
        windStrength = Math.Clamp(windStrength + sunDrive * 0.22f, 0.50f, 1.85f);
    }

    private GVector3 ResolveNearestRadialActor2Pos(GVector3 playerPos)
    {
        GVector3 bestPos = new(0.0f, -100000.0f, 0.0f);
        float bestDistSq = 40.0f * 40.0f;
        int count = Math.Min(_radialHollowSnapshot.EntityCount, _radialEntitiesSnapshot.Length);
        for (int i = 0; i < count; i++)
        {
            ref readonly var ent = ref _radialEntitiesSnapshot[i];
            if (ent.Alive == 0) continue;
            GVector3 ep = new(ent.Body.Position.X, ent.Body.Position.Y, ent.Body.Position.Z);
            float dSq = ep.DistanceSquaredTo(playerPos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestPos = ep;
            }
        }
        return bestPos;
    }

    private static void CheckRadialRingMoved(
        GVector3 camOff,
        float cellMeters,
        ref int lastBaseX,
        ref int lastBaseY,
        ref int lastBaseZ,
        ref bool ringDirty)
    {
        int bx = (int)MathF.Floor(camOff.X / cellMeters);
        int by = (int)MathF.Floor(camOff.Y / cellMeters);
        int bz = (int)MathF.Floor(camOff.Z / cellMeters);
        if (bx != lastBaseX || by != lastBaseY || bz != lastBaseZ)
        {
            lastBaseX = bx;
            lastBaseY = by;
            lastBaseZ = bz;
            ringDirty = true;
        }
    }

    private static void UpdateRadialAaaGrassUniforms(
        ShaderMaterial? mat,
        GVector3 sphereCenter,
        float simTime,
        GVector2 windDir,
        float windStrength,
        GVector3 playerPos,
        GVector3 playerVel,
        GVector3 mountPos,
        float mountRadius,
        GVector3 actorPos2)
    {
        if (mat == null) return;
        mat.SetShaderParameter(AaaGrassSystem.UniformSphereCenter, sphereCenter);
        mat.SetShaderParameter(AaaGrassSystem.UniformSimTime, simTime);
        mat.SetShaderParameter(AaaGrassSystem.UniformWindDir, windDir);
        mat.SetShaderParameter(AaaGrassSystem.UniformWindStrength, windStrength);
        mat.SetShaderParameter(AaaGrassSystem.UniformPlayerPos, playerPos);
        mat.SetShaderParameter(AaaGrassSystem.UniformPlayerVel, playerVel);
        mat.SetShaderParameter(AaaGrassSystem.UniformMountPos, mountPos);
        mat.SetShaderParameter(AaaGrassSystem.UniformMountRadius, mountRadius);
        mat.SetShaderParameter(AaaGrassSystem.UniformActorPos2, actorPos2);
    }

    private static void BeginRadialGrassRingSlice(
        RadialGrassRingSliceState state,
        GVector3 camPos,
        GVector3 sphereCenter,
        float innerR,
        float waterTableR,
        int domAxis,
        float domSign,
        float camA,
        float camB,
        float cellMeters,
        int halfCells,
        float minDist,
        float maxDist,
        int maxCapacity,
        ulong seedSalt)
    {
        state.InProgress = true;
        state.NextDa = -halfCells;
        state.BaseA = (int)MathF.Floor(camA / cellMeters);
        state.BaseB = (int)MathF.Floor(camB / cellMeters);
        state.HalfCells = halfCells;
        state.DomAxis = domAxis;
        state.DomSign = domSign;
        state.InnerR = innerR;
        state.WaterTableR = waterTableR;
        state.CellMeters = cellMeters;
        state.MinDist = minDist;
        state.MaxDist = maxDist;
        state.MaxCapacity = maxCapacity;
        state.SeedSalt = seedSalt;
        state.CamPos = camPos;
        state.SphereCenter = sphereCenter;
        state.GrassIdx = 0;
        state.MinBounds = new GVector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        state.MaxBounds = new GVector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
    }

    private void StepRadialGrassRingSlice(
        MultiMesh mm,
        float[] liveBuffer,
        RadialGrassRingSliceState state)
    {
        long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        double budgetMs = mm.VisibleInstanceCount == 0 ? 4.0 : 1.1;
        long budgetTicks = (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);

        int baseA = state.BaseA;
        int baseB = state.BaseB;
        int halfCells = state.HalfCells;
        int domAxis = state.DomAxis;
        float domSign = state.DomSign;
        float innerR = state.InnerR;
        float waterTableR = state.WaterTableR;
        float cellMeters = state.CellMeters;
        GVector3 camPos = state.CamPos;
        GVector3 sphereCenter = state.SphereCenter;
        int maxCapacity = state.MaxCapacity;
        ulong seedSalt = state.SeedSalt;

        float paddedMin = MathF.Max(0.0f, state.MinDist - cellMeters * 1.5f);
        float paddedMax = state.MaxDist + cellMeters * 1.5f;
        float paddedMinSq = paddedMin * paddedMin;
        float paddedMaxSq = paddedMax * paddedMax;
        float quickMaxSq = (paddedMax + 2.0f * cellMeters) * (paddedMax + 2.0f * cellMeters);
        float maxAllowedRSq = (waterTableR + 2.0f) * (waterTableR + 2.0f);
        float rockPeakStart = MathF.Max(34.0f, _radialHollowConfig.ReliefAmplitude * 0.36f);
        bool hasBeaches = innerR >= 100.0f;
        float beachMinR = waterTableR - 4.0f;

        GVector3 minBounds = state.MinBounds;
        GVector3 maxBounds = state.MaxBounds;
        int grassIdx = state.GrassIdx;
        float[] bulkBuffer = state.StagingBuffer;

        for (; state.NextDa <= halfCells && grassIdx < maxCapacity; state.NextDa++)
        {
            int dA = state.NextDa;
            int iA = baseA + dA;
            float colA = (iA + 0.5f) * cellMeters;
            float minAbsA = iA >= 0 ? iA * cellMeters : MathF.Abs((iA + 1) * cellMeters);

            bool lockEntered = _radialHollowLoop != null && System.Threading.Monitor.TryEnter(_radialHollowLock);
            VoxelWorld? world = lockEntered ? _radialHollowLoop!.World : null;
            try
            {
                for (int dB = -halfCells; dB <= halfCells && grassIdx < maxCapacity; dB++)
                {
                    int iB = baseB + dB;
                    float colB = (iB + 0.5f) * cellMeters;
                    float minAbsB = iB >= 0 ? iB * cellMeters : MathF.Abs((iB + 1) * cellMeters);
                    if ((minAbsA * minAbsA) + (minAbsB * minAbsB) > maxAllowedRSq) continue;

                    float remColSq = (innerR * innerR) - (colA * colA) - (colB * colB);
                    if (remColSq <= 1.0f) continue;

                    float cDomGuess = domSign * MathF.Sqrt(remColSq);
                    SVector3 guessOff = domAxis switch
                    {
                        0 => new SVector3(cDomGuess, colA, colB),
                        1 => new SVector3(colA, cDomGuess, colB),
                        _ => new SVector3(colA, colB, cDomGuess)
                    };
                    float approxSurfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, SVector3.Normalize(guessOff));
                    float remSurfSq = (approxSurfR * approxSurfR) - (colA * colA) - (colB * colB);
                    if (remSurfSq <= 0.0f && (approxSurfR * approxSurfR) - (minAbsA * minAbsA) - (minAbsB * minAbsB) <= 0.0f)
                    {
                        continue;
                    }

                    float cDomSurf = domSign * MathF.Sqrt(MathF.Max(0.0f, remSurfSq));
                    int iDomCenter = (int)MathF.Floor(cDomSurf / cellMeters);

                    for (int dDom = -3; dDom <= 3 && grassIdx < maxCapacity; dDom++)
                    {
                        int iDom = iDomCenter + dDom;
                        int ix = domAxis == 0 ? iDom : iA;
                        int iy = domAxis == 0 ? iA : (domAxis == 1 ? iDom : iB);
                        int iz = domAxis == 2 ? iDom : iB;

                        ulong h = HashRadialGrassCell3D(seedSalt, ix, iy, iz);
                        float u3 = ((h >> 48) & 0xFFFFUL) / 65535.0f;
                        if (u3 <= 0.14f) continue;

                        float u0 = (h & 0xFFFFUL) / 65535.0f;
                        float u1 = ((h >> 16) & 0xFFFFUL) / 65535.0f;
                        float u2 = ((h >> 32) & 0xFFFFUL) / 65535.0f;

                        SVector3 cellPos = new(
                            (ix + 0.05f + 0.90f * u0) * cellMeters,
                            (iy + 0.05f + 0.90f * u1) * cellMeters,
                            (iz + 0.05f + 0.90f * u2) * cellMeters);

                        float qDx = (sphereCenter.X + cellPos.X) - camPos.X;
                        float qDy = (sphereCenter.Y + cellPos.Y) - camPos.Y;
                        float qDz = (sphereCenter.Z + cellPos.Z) - camPos.Z;
                        if ((qDx * qDx) + (qDy * qDy) + (qDz * qDz) > quickMaxSq) continue;

                        float rCellSq = cellPos.LengthSquared();
                        if (rCellSq < 1.0f) continue;
                        float rCell = MathF.Sqrt(rCellSq);
                        if (MathF.Abs(rCell - approxSurfR) > cellMeters * 1.45f) continue;

                        SVector3 cellDir = cellPos / rCell;
                        float surfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, cellDir);
                        SVector3 surfacePt = cellDir * surfR;

                        // Continuous 3D world-space cell ownership (zero octant boundary teleportation)
                        if ((int)MathF.Floor(surfacePt.X / cellMeters) != ix ||
                            (int)MathF.Floor(surfacePt.Y / cellMeters) != iy ||
                            (int)MathF.Floor(surfacePt.Z / cellMeters) != iz)
                        {
                            continue;
                        }

                        if (surfR > waterTableR - 0.15f) continue;
                        if (hasBeaches && surfR >= beachMinR) continue;

                        GVector3 wPos = sphereCenter + new GVector3(surfacePt.X, surfacePt.Y, surfacePt.Z);
                        float distSq = wPos.DistanceSquaredTo(camPos);
                        if (distSq > paddedMaxSq || distSq < paddedMinSq) continue;

                        float inwardH = innerR - surfR;
                        if (inwardH > rockPeakStart) continue;

                        HollowTerrainMicroclimate micro = HollowSphereGenerator.EvaluateMicroclimateAt(in _radialHollowConfig, cellDir);
                        if (micro.Slope01 > 0.42f) continue;
                        if (micro.Biome == HollowBiomeKind.VolcanicBasalt || micro.Biome == HollowBiomeKind.SunlitMesa) continue;
                        if (micro.Talus01 > 0.42f && micro.Fertility01 < 0.35f) continue;

                        if (!EvaluateRadialTerrainSurfaceAndNormal(
                            in _radialHollowConfig,
                            sphereCenter,
                            cellDir,
                            out _,
                            out _,
                            out GVector3 up,
                            out _,
                            out float slopeDot,
                            world)) continue;
                        if (slopeDot < RadialFloraMinSlopeDot) continue;

                        GVector3 refAx = MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Right;
                        GVector3 right = refAx.Cross(up).Normalized();
                        float yaw = u2 * TwoPiTrees;
                        GVector3 rotRight = (right * MathF.Cos(yaw) + up.Cross(right) * MathF.Sin(yaw)).Normalized();
                        GVector3 rotFwd = rotRight.Cross(up).Normalized();
                        Basis basis = new(rotRight, up, rotFwd);

                        float dryness01 = Math.Clamp((1.0f - micro.Moisture01 * 1.45f) + micro.Slope01 * 0.35f + (u2 - 0.5f) * 0.14f, 0.0f, 1.0f);
                        float gWidth = 0.66f + u0 * 0.44f;
                        float gHeight = (0.54f + u1 * 0.56f) * (0.85f + micro.Fertility01 * 0.30f);
                        Basis scaledBasis = basis.ScaledLocal(new GVector3(gWidth, gHeight, gWidth));
                        float slopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (slopeDot * slopeDot))) / MathF.Max(0.1f, slopeDot);
                        GVector3 instOrigin = wPos - up * (0.04f + 0.18f * slopeTan * gWidth);

                        GColor gCol = micro.Biome switch
                        {
                            HollowBiomeKind.AmethystCrystalGrove => new GColor(0.20f, 0.52f + u2 * 0.15f, 0.46f + u3 * 0.18f),
                            HollowBiomeKind.RedwoodHighlands => new GColor(0.22f + u2 * 0.10f, 0.52f + u1 * 0.14f, 0.18f),
                            _ => new GColor(0.16f + u2 * 0.12f, 0.58f + micro.Moisture01 * 0.18f, 0.20f + u3 * 0.08f)
                        };
                        GColor customData = new(dryness01, u2, u3, gHeight);

                        AaaGrassSystem.WriteMultiMeshInstance(bulkBuffer, grassIdx++, in scaledBasis, in instOrigin, in gCol, in customData);

                        if (instOrigin.X < minBounds.X) minBounds.X = instOrigin.X;
                        if (instOrigin.Y < minBounds.Y) minBounds.Y = instOrigin.Y;
                        if (instOrigin.Z < minBounds.Z) minBounds.Z = instOrigin.Z;
                        if (instOrigin.X > maxBounds.X) maxBounds.X = instOrigin.X;
                        if (instOrigin.Y > maxBounds.Y) maxBounds.Y = instOrigin.Y;
                        if (instOrigin.Z > maxBounds.Z) maxBounds.Z = instOrigin.Z;
                    }
                }
            }
            finally
            {
                if (lockEntered) System.Threading.Monitor.Exit(_radialHollowLock);
            }

            if ((System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) >= budgetTicks)
            {
                state.NextDa++;
                state.GrassIdx = grassIdx;
                state.MinBounds = minBounds;
                state.MaxBounds = maxBounds;
                return;
            }
        }

        state.InProgress = false;
        state.GrassIdx = grassIdx;
        Array.Copy(bulkBuffer, liveBuffer, bulkBuffer.Length);
        mm.VisibleInstanceCount = grassIdx;
        if (grassIdx > 0)
        {
            GVector3 pad = new(1.5f, 1.5f, 1.5f);
            mm.CustomAabb = new Aabb(minBounds - pad, (maxBounds - minBounds) + pad * 2.0f);
            RenderingServer.MultimeshSetBuffer(mm.GetRid(), liveBuffer);
        }
        else
        {
            mm.CustomAabb = new Aabb(camPos, GVector3.One);
        }
    }

    private static ulong HashRadialGrassCell3D(ulong seedSalt, int ix, int iy, int iz)
    {
        ulong h = SplitMixMist64(seedSalt ^ ((ulong)(uint)ix * 0xBF58476D1CE4E5B9UL));
        h = SplitMixMist64(h ^ ((ulong)(uint)iy * 0x94D049BB133111EBUL));
        return SplitMixMist64(h ^ ((ulong)(uint)iz * 0xD6E8FEB86659FD93UL));
    }

    private void UpdateRadialVolcanicRosettesUnsafe(
        GVector3 camPos,
        GVector3 sphereCenter,
        float innerR,
        float waterTableR,
        int domAxis,
        int domSignBit,
        float domSign,
        float camA,
        float camB,
        ulong seedSalt)
    {
        if (_radialVolcanicRosetteMultiMesh == null) return;

        int baseA = (int)MathF.Floor(camA / RosetteGridCellMeters);
        int baseB = (int)MathF.Floor(camB / RosetteGridCellMeters);
        float maxDistSq = RosetteMaxDistanceMeters * RosetteMaxDistanceMeters;
        int rosetteIdx = 0;

        for (int dA = -RosetteGridHalfCells; dA <= RosetteGridHalfCells && rosetteIdx < MaxVolcanicRosetteInstances; dA++)
        {
            int iA = baseA + dA;
            for (int dB = -RosetteGridHalfCells; dB <= RosetteGridHalfCells && rosetteIdx < MaxVolcanicRosetteInstances; dB++)
            {
                int iB = baseB + dB;
                ulong h = MixAmethystMistHash(seedSalt, domAxis, domSignBit, iA, iB);
                float u0 = (h & 0xFFFFUL) / 65535.0f;
                float u1 = ((h >> 16) & 0xFFFFUL) / 65535.0f;
                if (u1 <= 0.80f) continue;

                float u2 = ((h >> 32) & 0xFFFFUL) / 65535.0f;
                float u3 = ((h >> 48) & 0xFFFFUL) / 65535.0f;
                float cA = (iA + 0.12f + 0.76f * u0) * RosetteGridCellMeters;
                float cB = (iB + 0.12f + 0.76f * u1) * RosetteGridCellMeters;
                float remSq = (innerR * innerR) - (cA * cA) - (cB * cB);
                if (remSq <= 1.0f) continue;

                float cDom = domSign * MathF.Sqrt(remSq);
                SVector3 rawOff = domAxis switch
                {
                    0 => new SVector3(cDom, cA, cB),
                    1 => new SVector3(cA, cDom, cB),
                    _ => new SVector3(cA, cB, cDom)
                };
                SVector3 cellDir = SVector3.Normalize(rawOff);
                if (!EvaluateRadialTerrainSurfaceAndNormal(
                    in _radialHollowConfig,
                    sphereCenter,
                    cellDir,
                    out float surfR,
                    out GVector3 wPos,
                    out GVector3 up,
                    out GVector3 terrainNormal,
                    out float slopeDot)) continue;
                if (surfR > waterTableR - 0.15f) continue;
                if (slopeDot < RadialFloraMinSlopeDot) continue;

                float inwardH = innerR - surfR;
                if (inwardH <= 8.0f) continue;

                if (wPos.DistanceSquaredTo(camPos) > maxDistSq) continue;

                HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in _radialHollowConfig, cellDir, out _, out _, out _);
                if (biome != HollowBiomeKind.VolcanicBasalt) continue;

                GVector3 alignUp = (up + terrainNormal).Normalized();
                GVector3 refAx = MathF.Abs(alignUp.Y) < 0.9f ? GVector3.Up : GVector3.Right;
                GVector3 right = refAx.Cross(alignUp).Normalized();
                float yaw = u2 * TwoPiTrees;
                GVector3 rotRight = (right * MathF.Cos(yaw) + alignUp.Cross(right) * MathF.Sin(yaw)).Normalized();
                GVector3 rotFwd = rotRight.Cross(alignUp).Normalized();
                Basis basis = new(rotRight, alignUp, rotFwd);

                float rs = 0.65f + u0 * 0.95f;
                float slopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (slopeDot * slopeDot))) / MathF.Max(0.1f, slopeDot);
                _radialVolcanicRosetteMultiMesh.SetInstanceTransform(
                    rosetteIdx,
                    new Transform3D(basis.ScaledLocal(new GVector3(rs, rs * 0.72f, rs)), wPos - alignUp * ((0.06f + 0.24f * slopeTan) * rs)));
                _radialVolcanicRosetteMultiMesh.SetInstanceColor(
                    rosetteIdx++,
                    new GColor(0.32f + u2 * 0.12f, 0.46f + u3 * 0.14f, 0.20f));
            }
        }

        _radialVolcanicRosetteMultiMesh.VisibleInstanceCount = rosetteIdx;
    }
}
