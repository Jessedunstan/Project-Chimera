using System;
using System.Threading.Tasks;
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
    private long _lastRadialGrassLod0MoveRebuildTicks;
    private GVector3 _lastGrassCamPos = new(float.NaN, float.NaN, float.NaN);
    private long _lastGrassCamCheckTicks;
    private float[] _radialGrassBuf0 = new float[AaaGrassSystem.Lod0InstanceCapacity * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private int _radialGrassLastBaseX1 = int.MinValue;
    private int _radialGrassLastBaseY1 = int.MinValue;
    private int _radialGrassLastBaseZ1 = int.MinValue;
    private bool _radialGrassDirty1 = true;
    private float[] _radialGrassBuf1 = new float[AaaGrassSystem.Lod1InstanceCapacity * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private int _radialGrassLastBaseX2 = int.MinValue;
    private int _radialGrassLastBaseY2 = int.MinValue;
    private int _radialGrassLastBaseZ2 = int.MinValue;
    private bool _radialGrassDirty2 = true;
    private float[] _radialGrassBuf2 = new float[AaaGrassSystem.Lod2InstanceCapacity * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private GVector3 _lastRosetteCamPos = new(float.NaN, 0f, 0f);
    private float[] _rosetteLiveBuffer = new float[MaxVolcanicRosetteInstances * 16];
    private float[] _rosetteStagingBuffer = new float[MaxVolcanicRosetteInstances * 16];
    private bool _rosetteSliceInProgress;
    private int _rosetteSliceNextDa;
    private int _rosetteSliceNextDb;
    private int _rosetteSliceBaseA;
    private int _rosetteSliceBaseB;
    private int _rosetteSliceDomAxis;
    private int _rosetteSliceDomSignBit;
    private float _rosetteSliceDomSign;
    private float _rosetteSliceCamA;
    private float _rosetteSliceCamB;
    private float _rosetteSliceInnerR;
    private float _rosetteSliceWaterTableR;
    private ulong _rosetteSliceSeedSalt;
    private GVector3 _rosetteSliceCamPos;
    private GVector3 _rosetteSliceSphereCenter;
    private int _rosetteSliceIdx;
    private volatile bool _grassAndDetailDirty = true;
    private volatile bool _radialUnderstoryDirty;
    private long _lastRadialGrassMutationEpoch = -1;
    private bool _grassAndDetailNodesInitialized;
    private bool _grassUniformsInitialized;
    private ulong _lastGrassUniformSimTick = ulong.MaxValue;
    private float _lastGrassSimTime = float.NaN;
    private GVector2 _lastGrassWindDir = new(float.NaN, float.NaN);
    private float _lastGrassWindStrength = float.NaN;
    private GVector3 _lastGrassPlayerPos = new(float.NaN, float.NaN, float.NaN);
    private GVector3 _lastGrassPlayerVel = new(float.NaN, float.NaN, float.NaN);
    private GVector3 _lastGrassMountPos = new(float.NaN, float.NaN, float.NaN);
    private float _lastGrassMountRadius = float.NaN;
    private GVector3 _lastGrassActorPos2 = new(float.NaN, float.NaN, float.NaN);

    private bool[] _understoryHasMound = Array.Empty<bool>();
    private Transform3D[] _understoryMoundXf = Array.Empty<Transform3D>();
    private GColor[] _understoryMoundCol = Array.Empty<GColor>();
    private byte[] _understoryCactiCount = Array.Empty<byte>();
    private Transform3D[] _understoryCactiXf = Array.Empty<Transform3D>();
    private byte[] _understoryMushCount = Array.Empty<byte>();
    private Transform3D[] _understoryMushXf = Array.Empty<Transform3D>();
    private GColor[] _understoryMushCol = Array.Empty<GColor>();
    private byte[] _understoryPodCount = Array.Empty<byte>();
    private Transform3D[] _understoryPodXf = Array.Empty<Transform3D>();
    private GColor[] _understoryPodCol = Array.Empty<GColor>();

    private sealed class RadialGrassRingSliceState
    {
        public bool InProgress;
        public int NextDa;
        public int NextDb;
        public int NextDdom;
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
        public float CamA;
        public float CamB;
        public int MaxCapacity;
        public ulong SeedSalt;
        public GVector3 CamPos;
        public GVector3 SphereCenter;
        public int GrassIdx;
        public GVector3 MinBounds;
        public GVector3 MaxBounds;
        public float[] StagingBuffer;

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
                useCustomData: true,
                castShadow: GeometryInstance3D.ShadowCastingSetting.Off);
            _radialGrassLod0Inst.ExtraCullMargin = 24.0f;
        }

        if (_radialGrassLod1Inst == null || !IsInstanceValid(_radialGrassLod1Inst))
        {
            (_radialGrassLod1Mm, _radialGrassLod1Inst) = CreateRadialFloraLayer(
                "RadialAaaGrassLod1",
                AaaGrassSystem.Lod1InstanceCapacity,
                AaaGrassSystem.BuildGrassLod1ClumpMesh(),
                _radialGrassLod1Mat,
                useCustomData: true,
                castShadow: GeometryInstance3D.ShadowCastingSetting.Off);
            _radialGrassLod1Inst.ExtraCullMargin = 24.0f;
        }

        if (_radialGrassLod2Inst == null || !IsInstanceValid(_radialGrassLod2Inst))
        {
            (_radialGrassLod2Mm, _radialGrassLod2Inst) = CreateRadialFloraLayer(
                "RadialAaaGrassLod2",
                AaaGrassSystem.Lod2InstanceCapacity,
                AaaGrassSystem.BuildGrassLod2ClumpMesh(),
                _radialGrassLod2Mat,
                useCustomData: true,
                castShadow: GeometryInstance3D.ShadowCastingSetting.Off);
            _radialGrassLod2Inst.ExtraCullMargin = 24.0f;
        }

        if (_radialGroundDetailMultiMeshInst == null || !IsInstanceValid(_radialGroundDetailMultiMeshInst))
        {
            (_radialGroundDetailMultiMesh, _radialGroundDetailMultiMeshInst) = CreateRadialFloraLayer(
                "RadialGroundPebblesAndLitter", MaxGroundDetailInstances, BuildGroundDetailAndRootMoundMesh(), _radialGroundDetailMaterial, castShadow: GeometryInstance3D.ShadowCastingSetting.Off);
            _radialGroundDetailMultiMeshInst.Visible = false;
        }

        if (_radialVolcanicRosetteMultiMeshInst == null || !IsInstanceValid(_radialVolcanicRosetteMultiMeshInst))
            (_radialVolcanicRosetteMultiMesh, _radialVolcanicRosetteMultiMeshInst) = CreateRadialFloraLayer(
                "RadialVolcanicCushionRosettes", MaxVolcanicRosetteInstances, BuildVolcanicCushionRosetteMesh(), CreateUpgradedRadialFernShaderMaterialV2(sphereCenter), castShadow: GeometryInstance3D.ShadowCastingSetting.Off);

        if (_radialRootMoundMultiMeshInst == null || !IsInstanceValid(_radialRootMoundMultiMeshInst))
            (_radialRootMoundMultiMesh, _radialRootMoundMultiMeshInst) = CreateRadialFloraLayer(
                "RadialFloraRootSoilMounds", MaxUnderstoryClusterInstances, BuildGroundDetailAndRootMoundMesh(), _radialGroundDetailMaterial, castShadow: GeometryInstance3D.ShadowCastingSetting.Off);

        if (_radialSmallCactiMultiMeshInst == null || !IsInstanceValid(_radialSmallCactiMultiMeshInst))
            (_radialSmallCactiMultiMesh, _radialSmallCactiMultiMeshInst) = CreateRadialFloraLayer(
                "RadialPeyoteBarrelCacti", MaxUnderstoryClusterInstances, BuildPeyoteOrnateBarrelMesh(), CreateUpgradedRadialCactusShaderMaterialV2(sphereCenter), castShadow: GeometryInstance3D.ShadowCastingSetting.Off);

        if (_radialSmallMushroomsMultiMeshInst == null || !IsInstanceValid(_radialSmallMushroomsMultiMeshInst))
            (_radialSmallMushroomsMultiMesh, _radialSmallMushroomsMultiMeshInst) = CreateRadialFloraLayer(
                "RadialUnderstoryMushrooms", MaxUnderstoryClusterInstances, BuildFlutedMushroomCapMesh(), CreateRadialMushroomShaderMaterialV2(sphereCenter), castShadow: GeometryInstance3D.ShadowCastingSetting.Off);

        if (_radialDropPodMultiMeshInst == null || !IsInstanceValid(_radialDropPodMultiMeshInst))
            (_radialDropPodMultiMesh, _radialDropPodMultiMeshInst) = CreateRadialFloraLayer(
                "RadialGlowingDropPods", MaxUnderstoryClusterInstances, BuildGlowingDropPodMesh(), _radialDropPodMaterial, castShadow: GeometryInstance3D.ShadowCastingSetting.Off);

        _grassAndDetailNodesInitialized = true;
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
        VoxelWorld? world = null,
        float knownSurfR = float.NaN)
    {
        surfR = float.IsNaN(knownSurfR)
            ? HollowSphereGenerator.EvaluateLocalInnerRadius(in config, radialDir)
            : knownSurfR;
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

        // Also verify VoxelWorld solidity across a continuous radial column when chunks are loaded (prevents hovering over 1m+ dug pits & placed blocks)
        if (world != null)
        {
            // Reject if buried under placed solid blocks or submerged in fluid
            SVector3 probeAboveSolid = sCenter + (radialDir * (surfR - 0.95f));
            int wxAbove = (int)MathF.Floor(probeAboveSolid.X);
            int wyAbove = (int)MathF.Floor(probeAboveSolid.Y);
            int wzAbove = (int)MathF.Floor(probeAboveSolid.Z);
            ChunkCoord ccAbove = VoxelWorld.WorldToChunk(wxAbove, wyAbove, wzAbove, out int lxAbove, out int lyAbove, out int lzAbove);
            if (world.TryGetChunk(ccAbove, out VoxelChunk? chunkAbove) && chunkAbove.GetVoxel(lxAbove, lyAbove, lzAbove).IsSolid)
            {
                terrainNormal = radialUp;
                slopeDot = 0.0f;
                return false;
            }

            SVector3 probeAboveFluid = sCenter + (radialDir * (surfR - 0.35f));
            int wxFld = (int)MathF.Floor(probeAboveFluid.X);
            int wyFld = (int)MathF.Floor(probeAboveFluid.Y);
            int wzFld = (int)MathF.Floor(probeAboveFluid.Z);
            ChunkCoord ccFld = VoxelWorld.WorldToChunk(wxFld, wyFld, wzFld, out int lxFld, out int lyFld, out int lzFld);
            if (world.TryGetChunk(ccFld, out VoxelChunk? chunkFld) && chunkFld.GetVoxel(lxFld, lyFld, lzFld).IsFluid)
            {
                terrainNormal = radialUp;
                slopeDot = 0.0f;
                return false;
            }

            bool anySubChunkLoaded = false;
            bool hasNearRootSolid = false;
            for (float d = 0.05f; d <= 1.50f; d += 0.35f)
            {
                SVector3 probe = sCenter + (radialDir * (surfR + d));
                int wx = (int)MathF.Floor(probe.X);
                int wy = (int)MathF.Floor(probe.Y);
                int wz = (int)MathF.Floor(probe.Z);
                ChunkCoord cc = VoxelWorld.WorldToChunk(wx, wy, wz, out int lx, out int ly, out int lz);
                if (!world.TryGetChunk(cc, out VoxelChunk? chunk)) continue;

                anySubChunkLoaded = true;
                Chimera.Core.Voxels.Voxel v = chunk.GetVoxel(lx, ly, lz);
                if (v.IsFluid)
                {
                    terrainNormal = radialUp;
                    slopeDot = 0.0f;
                    return false;
                }

                if (d <= 0.75f)
                {
                    if (v.IsSolid)
                    {
                        hasNearRootSolid = true;
                    }
                    else
                    {
                        SVector3 voxCenter = new(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                        if (HollowSphereGenerator.EvaluateSdf(voxCenter, in config) <= 0.0f)
                        {
                            terrainNormal = radialUp;
                            slopeDot = 0.0f;
                            return false;
                        }
                    }
                }
                else if (!v.IsSolid)
                {
                    terrainNormal = radialUp;
                    slopeDot = 0.0f;
                    return false;
                }
            }

            if (anySubChunkLoaded && !hasNearRootSolid)
            {
                terrainNormal = radialUp;
                slopeDot = 0.0f;
                return false;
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

    private void UpdateRadialGrassAndDetailUnsafe(
        GVector3 camPos,
        GVector3 sphereCenter,
        bool simTimeChanged = true,
        bool allowHeavyStep = true,
        long fxDeadlineTicks = long.MaxValue)
    {
        if (!_grassAndDetailNodesInitialized || _radialHollowRoot == null)
        {
            SetOverworldAaaGrassVisible(false);
            EnsureGrassAndDetailLayersInitialized(sphereCenter);
            if (_radialGroundDetailMultiMesh != null) _radialGroundDetailMultiMesh.VisibleInstanceCount = 0;
            if (_radialGroundDetailMultiMeshInst != null && IsInstanceValid(_radialGroundDetailMultiMeshInst))
                _radialGroundDetailMultiMeshInst.Visible = false;
        }
        if (_radialGrassLod0Mm == null || _radialGrassLod1Mm == null || _radialGrassLod2Mm == null) return;

        ulong curTick = _radialHollowSnapshot.LastTick;
        if (!_grassUniformsInitialized || simTimeChanged || curTick != _lastGrassUniformSimTick)
        {
            _lastGrassUniformSimTick = curTick;
            // Update dynamic shader uniforms only when sim ticked (60Hz) and values changed
            float simTime = curTick * SimulationConstants.FixedMicroDeltaTime;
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

            GVector3 mountPos = (_radialFlyingMountNode != null && _radialFlyingMountNode.Visible)
                ? _radialFlyingMountNode.Position
                : new GVector3(0.0f, -100000.0f, 0.0f);
            const float mountRadius = 2.20f;
            GVector3 actorPos2 = ResolveNearestRadialActor2Pos(playerPos);

            ResolveRadialWorldWind(out GVector2 windDir, out float windStrength);

            UpdateRadialAaaGrassUniformsCached(simTime, windDir, windStrength, playerPos, playerVel, mountPos, mountRadius, actorPos2);
        }

        if (!allowHeavyStep) return;

        long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        float camSpeedSq = 0.0f;
        if (_lastGrassCamCheckTicks != 0 && float.IsFinite(_lastGrassCamPos.X))
        {
            double dtSec = (double)(nowTicks - _lastGrassCamCheckTicks) / System.Diagnostics.Stopwatch.Frequency;
            if (dtSec > 1e-4 && dtSec < 1.0)
            {
                camSpeedSq = (float)(camPos.DistanceSquaredTo(_lastGrassCamPos) / (dtSec * dtSec));
            }
        }
        _lastGrassCamPos = camPos;
        _lastGrassCamCheckTicks = nowTicks;

        float heroSpeedSq = _cameraController != null
            ? _cameraController.HeroVelocity.LengthSquared()
            : ((_radialHollowSnapshot.PlayerBody.Velocity.X * _radialHollowSnapshot.PlayerBody.Velocity.X) +
               (_radialHollowSnapshot.PlayerBody.Velocity.Y * _radialHollowSnapshot.PlayerBody.Velocity.Y) +
               (_radialHollowSnapshot.PlayerBody.Velocity.Z * _radialHollowSnapshot.PlayerBody.Velocity.Z));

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

        long curEpoch = System.Threading.Interlocked.Read(ref _radialVoxelMutationEpoch);
        if (curEpoch != _lastRadialGrassMutationEpoch)
        {
            _lastRadialGrassMutationEpoch = curEpoch;
            _grassAndDetailDirty = true;
            _radialGrassDirty0 = true;
            _radialGrassDirty1 = true;
            _radialGrassDirty2 = true;
            _radialRingSlice0.InProgress = false;
            _radialRingSlice1.InProgress = false;
            _radialRingSlice2.InProgress = false;
            _rosetteSliceInProgress = false;
        }

        if (_grassAndDetailDirty)
        {
            _radialGrassDirty0 = true;
            _radialGrassDirty1 = true;
            _radialGrassDirty2 = true;
            _rosetteSliceInProgress = false;
        }

        bool lod0MutationOrDirty = _grassAndDetailDirty || _radialGrassDirty0;
        if (!lod0MutationOrDirty)
        {
            bool highSpeed = MathF.Max(heroSpeedSq, camSpeedSq) > (8.0f * 8.0f);
            int lod0CellThreshold = highSpeed ? 4 : 2;
            long lod0CooldownTicks = highSpeed ? (System.Diagnostics.Stopwatch.Frequency / 4) : 0L;
            if (CheckRadialRingMoved(
                camOff,
                AaaGrassSystem.Lod0CellMeters,
                ref _radialGrassLastBaseX0,
                ref _radialGrassLastBaseY0,
                ref _radialGrassLastBaseZ0,
                ref _radialGrassDirty0,
                lod0CellThreshold,
                nowTicks,
                _lastRadialGrassLod0MoveRebuildTicks,
                lod0CooldownTicks))
            {
                _lastRadialGrassLod0MoveRebuildTicks = nowTicks;
            }
        }
        else
        {
            CheckRadialRingMoved(camOff, AaaGrassSystem.Lod0CellMeters, ref _radialGrassLastBaseX0, ref _radialGrassLastBaseY0, ref _radialGrassLastBaseZ0, ref _radialGrassDirty0);
            _lastRadialGrassLod0MoveRebuildTicks = nowTicks;
        }
        CheckRadialRingMoved(camOff, AaaGrassSystem.Lod1CellMeters, ref _radialGrassLastBaseX1, ref _radialGrassLastBaseY1, ref _radialGrassLastBaseZ1, ref _radialGrassDirty1);
        CheckRadialRingMoved(camOff, AaaGrassSystem.Lod2CellMeters, ref _radialGrassLastBaseX2, ref _radialGrassLastBaseY2, ref _radialGrassLastBaseZ2, ref _radialGrassDirty2);

        // Time-budgeted / row-sliced ring rebuilds (strictly within fxDeadlineTicks)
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

        bool didGrassRingWork = false;
        if (_radialRingSlice0.InProgress)
        {
            StepRadialGrassRingSlice(_radialGrassLod0Mm, ref _radialGrassBuf0, _radialRingSlice0, fxDeadlineTicks);
            didGrassRingWork = true;
        }
        else if (_radialRingSlice1.InProgress)
        {
            StepRadialGrassRingSlice(_radialGrassLod1Mm, ref _radialGrassBuf1, _radialRingSlice1, fxDeadlineTicks);
            didGrassRingWork = true;
        }
        else if (_radialRingSlice2.InProgress)
        {
            StepRadialGrassRingSlice(_radialGrassLod2Mm, ref _radialGrassBuf2, _radialRingSlice2, fxDeadlineTicks);
            didGrassRingWork = true;
        }

        if (!didGrassRingWork &&
            _radialVolcanicRosetteMultiMesh != null &&
            System.Diagnostics.Stopwatch.GetTimestamp() < fxDeadlineTicks &&
            (_rosetteSliceInProgress || _grassAndDetailDirty ||
             float.IsNaN(_lastRosetteCamPos.X) ||
             camPos.DistanceSquaredTo(_lastRosetteCamPos) >= (3.2f * 3.2f)))
        {
            UpdateRadialVolcanicRosettesUnsafe(camPos, sphereCenter, innerR, waterTableR, domAxis, domSignBit, domSign, camA, camB, seedSalt, fxDeadlineTicks);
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

    private static bool CheckRadialRingMoved(
        GVector3 camOff,
        float cellMeters,
        ref int lastBaseX,
        ref int lastBaseY,
        ref int lastBaseZ,
        ref bool ringDirty,
        int cellThreshold = 2,
        long nowTicks = 0,
        long lastRebuildTicks = 0,
        long cooldownTicks = 0)
    {
        int bx = (int)MathF.Floor(camOff.X / cellMeters);
        int by = (int)MathF.Floor(camOff.Y / cellMeters);
        int bz = (int)MathF.Floor(camOff.Z / cellMeters);
        if (lastBaseX == int.MinValue)
        {
            lastBaseX = bx;
            lastBaseY = by;
            lastBaseZ = bz;
            ringDirty = true;
            return true;
        }

        if (Math.Abs(bx - lastBaseX) >= cellThreshold ||
            Math.Abs(by - lastBaseY) >= cellThreshold ||
            Math.Abs(bz - lastBaseZ) >= cellThreshold)
        {
            if (cooldownTicks <= 0 || (nowTicks - lastRebuildTicks) >= cooldownTicks)
            {
                lastBaseX = bx;
                lastBaseY = by;
                lastBaseZ = bz;
                ringDirty = true;
                return true;
            }
        }
        return false;
    }

    private void UpdateRadialAaaGrassUniformsCached(
        float simTime,
        GVector2 windDir,
        float windStrength,
        GVector3 playerPos,
        GVector3 playerVel,
        GVector3 mountPos,
        float mountRadius,
        GVector3 actorPos2)
    {
        bool forceAll = !_grassUniformsInitialized;
        if (forceAll || simTime != _lastGrassSimTime)
        {
            _lastGrassSimTime = simTime;
            _radialGrassLod0Mat?.SetShaderParameter(AaaGrassSystem.UniformSimTime, simTime);
            _radialGrassLod1Mat?.SetShaderParameter(AaaGrassSystem.UniformSimTime, simTime);
            _radialGrassLod2Mat?.SetShaderParameter(AaaGrassSystem.UniformSimTime, simTime);
        }
        if (forceAll || windDir != _lastGrassWindDir)
        {
            _lastGrassWindDir = windDir;
            _radialGrassLod0Mat?.SetShaderParameter(AaaGrassSystem.UniformWindDir, windDir);
            _radialGrassLod1Mat?.SetShaderParameter(AaaGrassSystem.UniformWindDir, windDir);
            _radialGrassLod2Mat?.SetShaderParameter(AaaGrassSystem.UniformWindDir, windDir);
        }
        if (forceAll || windStrength != _lastGrassWindStrength)
        {
            _lastGrassWindStrength = windStrength;
            _radialGrassLod0Mat?.SetShaderParameter(AaaGrassSystem.UniformWindStrength, windStrength);
            _radialGrassLod1Mat?.SetShaderParameter(AaaGrassSystem.UniformWindStrength, windStrength);
            _radialGrassLod2Mat?.SetShaderParameter(AaaGrassSystem.UniformWindStrength, windStrength);
        }
        if (forceAll || playerPos != _lastGrassPlayerPos)
        {
            _lastGrassPlayerPos = playerPos;
            _radialGrassLod0Mat?.SetShaderParameter(AaaGrassSystem.UniformPlayerPos, playerPos);
            _radialGrassLod1Mat?.SetShaderParameter(AaaGrassSystem.UniformPlayerPos, playerPos);
            _radialGrassLod2Mat?.SetShaderParameter(AaaGrassSystem.UniformPlayerPos, playerPos);
        }
        if (forceAll || playerVel != _lastGrassPlayerVel)
        {
            _lastGrassPlayerVel = playerVel;
            _radialGrassLod0Mat?.SetShaderParameter(AaaGrassSystem.UniformPlayerVel, playerVel);
            _radialGrassLod1Mat?.SetShaderParameter(AaaGrassSystem.UniformPlayerVel, playerVel);
            _radialGrassLod2Mat?.SetShaderParameter(AaaGrassSystem.UniformPlayerVel, playerVel);
        }
        if (forceAll || mountPos != _lastGrassMountPos)
        {
            _lastGrassMountPos = mountPos;
            _radialGrassLod0Mat?.SetShaderParameter(AaaGrassSystem.UniformMountPos, mountPos);
            _radialGrassLod1Mat?.SetShaderParameter(AaaGrassSystem.UniformMountPos, mountPos);
            _radialGrassLod2Mat?.SetShaderParameter(AaaGrassSystem.UniformMountPos, mountPos);
        }
        if (forceAll || mountRadius != _lastGrassMountRadius)
        {
            _lastGrassMountRadius = mountRadius;
            _radialGrassLod0Mat?.SetShaderParameter(AaaGrassSystem.UniformMountRadius, mountRadius);
            _radialGrassLod1Mat?.SetShaderParameter(AaaGrassSystem.UniformMountRadius, mountRadius);
            _radialGrassLod2Mat?.SetShaderParameter(AaaGrassSystem.UniformMountRadius, mountRadius);
        }
        if (forceAll || actorPos2 != _lastGrassActorPos2)
        {
            _lastGrassActorPos2 = actorPos2;
            _radialGrassLod0Mat?.SetShaderParameter(AaaGrassSystem.UniformActorPos2, actorPos2);
            _radialGrassLod1Mat?.SetShaderParameter(AaaGrassSystem.UniformActorPos2, actorPos2);
            _radialGrassLod2Mat?.SetShaderParameter(AaaGrassSystem.UniformActorPos2, actorPos2);
        }
        _grassUniformsInitialized = true;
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
        state.NextDb = -halfCells;
        state.NextDdom = -3;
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
        state.CamA = camA;
        state.CamB = camB;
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
        ref float[] liveBuffer,
        RadialGrassRingSliceState state,
        long fxDeadlineTicks)
    {
        long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        double budgetMs = mm.VisibleInstanceCount == 0 ? 0.45 : 0.10;
        long localDeadline = startTicks + (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
        long deadlineTicks = Math.Min(localDeadline, fxDeadlineTicks);

        int baseA = state.BaseA;
        int baseB = state.BaseB;
        int halfCells = state.HalfCells;
        int domAxis = state.DomAxis;
        float domSign = state.DomSign;
        float innerR = state.InnerR;
        float waterTableR = state.WaterTableR;
        float cellMeters = state.CellMeters;
        float stateCamA = state.CamA;
        float stateCamB = state.CamB;
        GVector3 camPos = state.CamPos;
        GVector3 sphereCenter = state.SphereCenter;
        int maxCapacity = state.MaxCapacity;
        ulong seedSalt = state.SeedSalt;

        float paddedMin = MathF.Max(0.0f, state.MinDist - cellMeters * 2.5f);
        float paddedMax = state.MaxDist + cellMeters * 2.5f;
        float paddedMinSq = paddedMin * paddedMin;
        float paddedMaxSq = paddedMax * paddedMax;
        float quickMin = MathF.Max(0.0f, paddedMin - 2.0f * cellMeters);
        float quickMinSq = quickMin * quickMin;
        float quickMaxSq = (paddedMax + 2.0f * cellMeters) * (paddedMax + 2.0f * cellMeters);
        float colQuickMaxSq = (paddedMax + 2.5f * cellMeters) * (paddedMax + 2.5f * cellMeters);
        float maxAllowedRSq = (waterTableR + 2.0f) * (waterTableR + 2.0f);
        float rockPeakStart = MathF.Max(34.0f, _radialHollowConfig.ReliefAmplitude * 0.36f);
        bool hasBeaches = innerR >= 100.0f;
        float beachMinR = waterTableR - 4.0f;

        GVector3 minBounds = state.MinBounds;
        GVector3 maxBounds = state.MaxBounds;
        int grassIdx = state.GrassIdx;
        float[] bulkBuffer = state.StagingBuffer;

        int cellsChecked = 0;
        int heavyEvalCount = 0;
        VoxelWorld? world = _radialHollowVoxelWorld ?? _radialHollowLoop?.World;
        {
            for (; state.NextDa <= halfCells && grassIdx < maxCapacity; state.NextDa++, state.NextDb = -halfCells, state.NextDdom = -3)
            {
                int dA = state.NextDa;
                int iA = baseA + dA;
                float colA = (iA + 0.5f) * cellMeters;
                float minAbsA = iA >= 0 ? iA * cellMeters : MathF.Abs((iA + 1) * cellMeters);
                float dColA = colA - stateCamA;
                float dColASq = dColA * dColA;
                if (dColASq > colQuickMaxSq) continue;

                for (int dB = state.NextDb; dB <= halfCells && grassIdx < maxCapacity; dB++, state.NextDdom = -3)
                {
                    if (cellsChecked > 0 &&
                        System.Diagnostics.Stopwatch.GetTimestamp() >= deadlineTicks)
                    {
                        state.NextDb = dB;
                        state.GrassIdx = grassIdx;
                        state.MinBounds = minBounds;
                        state.MaxBounds = maxBounds;
                        return;
                    }
                    cellsChecked++;

                    int iB = baseB + dB;
                    float colB = (iB + 0.5f) * cellMeters;
                    float dColB = colB - stateCamB;
                    if (dColASq + (dColB * dColB) > colQuickMaxSq) continue;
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

                    for (int dDom = state.NextDdom; dDom <= 3 && grassIdx < maxCapacity; dDom++)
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
                        float qDistSq = (qDx * qDx) + (qDy * qDy) + (qDz * qDz);
                        if (qDistSq > quickMaxSq || qDistSq < quickMinSq) continue;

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

                        if (heavyEvalCount > 0 && System.Diagnostics.Stopwatch.GetTimestamp() >= deadlineTicks)
                        {
                            state.NextDb = dB;
                            state.NextDdom = dDom;
                            state.GrassIdx = grassIdx;
                            state.MinBounds = minBounds;
                            state.MaxBounds = maxBounds;
                            return;
                        }
                        heavyEvalCount++;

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
                            out GVector3 radialUp,
                            out GVector3 terrainNormal,
                            out float slopeDot,
                            world,
                            knownSurfR: surfR)) continue;
                        if (slopeDot < RadialFloraMinSlopeDot) continue;

                        GVector3 up = radialUp.Lerp(terrainNormal, 0.7f).Normalized();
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
                        float clumpRadius = 0.24f * gWidth;
                        GVector3 instOrigin = wPos - up * (clumpRadius * slopeTan + 0.05f);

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

                if (System.Diagnostics.Stopwatch.GetTimestamp() >= deadlineTicks)
                {
                    state.NextDa++;
                    state.NextDb = -halfCells;
                    state.NextDdom = -3;
                    state.GrassIdx = grassIdx;
                    state.MinBounds = minBounds;
                    state.MaxBounds = maxBounds;
                    return;
                }
            }
        }

        state.InProgress = false;
        state.GrassIdx = grassIdx;
        (state.StagingBuffer, liveBuffer) = (liveBuffer, state.StagingBuffer);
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
}
