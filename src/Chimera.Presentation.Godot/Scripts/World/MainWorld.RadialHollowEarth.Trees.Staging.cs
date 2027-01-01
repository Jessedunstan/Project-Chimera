using System;
using System.Threading.Tasks;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Clustered radial flora upload batches, staging builders, and baking helpers for Radial Hollow Earth.
/// </summary>
public partial class MainWorld
{
    private static readonly int[] s_floraBucketSizes = [64, 128, 256, 512, 1024, 2048, 4096, 8192, 16384];
    private static readonly float[][] s_floraUploadBuckets16 = CreateFloraUploadBuckets(16);
    private static readonly float[][] s_floraUploadBuckets20 = CreateFloraUploadBuckets(20);

    private sealed class RadialClusterUploadBatch
    {
        public float[] Data = Array.Empty<float>();
        public readonly int[] Offsets = new int[RadialFloraClusterCount];
        public readonly int[] Counts = new int[RadialFloraClusterCount];
        public readonly int[] WriteCursors = new int[RadialFloraClusterCount];
        public readonly GVector3[] MinBounds = new GVector3[RadialFloraClusterCount];
        public readonly GVector3[] MaxBounds = new GVector3[RadialFloraClusterCount];
        public readonly System.Numerics.Vector3[] Centers = new System.Numerics.Vector3[RadialFloraClusterCount];
        public readonly float[] Radii = new float[RadialFloraClusterCount];

        public void ResetCounts()
        {
            Array.Clear(Counts, 0, RadialFloraClusterCount);
            Array.Clear(WriteCursors, 0, RadialFloraClusterCount);
            for (int c = 0; c < RadialFloraClusterCount; c++)
            {
                MinBounds[c] = new GVector3(float.MaxValue, float.MaxValue, float.MaxValue);
                MaxBounds[c] = new GVector3(float.MinValue, float.MinValue, float.MinValue);
                Centers[c] = default;
                Radii[c] = 0.0f;
            }
        }

        public void PrepareOffsetsAndCapacity(int stride)
        {
            int totalInstances = 0;
            for (int c = 0; c < RadialFloraClusterCount; c++)
            {
                Offsets[c] = totalInstances * stride;
                WriteCursors[c] = 0;
                totalInstances += Counts[c];
            }
            int neededFloats = Math.Max(1, totalInstances * stride);
            if (Data.Length < neededFloats)
            {
                Data = new float[neededFloats];
            }
        }

        public void FinalizeBounds()
        {
            for (int c = 0; c < RadialFloraClusterCount; c++)
            {
                if (Counts[c] <= 0)
                {
                    Centers[c] = default;
                    Radii[c] = 0.0f;
                    continue;
                }
                GVector3 minB = MinBounds[c];
                GVector3 maxB = MaxBounds[c];
                GVector3 center = (minB + maxB) * 0.5f;
                Centers[c] = new System.Numerics.Vector3(center.X, center.Y, center.Z);
                Radii[c] = ((maxB - minB) * 0.5f).Length() + 14.0f;
            }
        }
    }

    private sealed class RadialClusteredFloraLayer
    {
        public string BaseName = string.Empty;
        public ArrayMesh Mesh = null!;
        public Material Material = null!;
        public bool UseCustomData;
        public bool CastShadowsNear;
        public readonly MultiMesh?[] MultiMeshes = new MultiMesh?[RadialFloraClusterCount];
        public readonly MultiMeshInstance3D?[] Instances = new MultiMeshInstance3D?[RadialFloraClusterCount];
        public RadialClusterUploadBatch LiveBatch = new();
        public RadialClusterUploadBatch BgBatch = new();
    }

    private readonly RadialClusteredFloraLayer?[] _radialFloraLayers = new RadialClusteredFloraLayer?[RadialFloraClusterLayerCount];
    private bool _radialInitialTreesBuilt;
    private bool _radialClusterUploadPending;
    private int _radialClusterUploadClusterCursor;
    private int _radialClusterUploadLayerCursor;
    private System.Numerics.Vector3 _lastFloraCullCamPos = new(float.NaN, 0f, 0f);
    private System.Numerics.Vector3 _lastFloraCullCamFwd = new(0f, 0f, -1f);
    private bool _radialFloraCullDirty = true;

    private readonly byte[] _bgTreeClusterIdx = new byte[20480];
    private readonly GVector3[] _bgTreePos = new GVector3[20480];
    private readonly GVector3[] _bgTreeUp = new GVector3[20480];
    private readonly GVector3[] _bgTreeRight = new GVector3[20480];
    private readonly GVector3[] _bgTreeFwd = new GVector3[20480];
    private readonly Basis[] _bgTreeOrient = new Basis[20480];
    private readonly float[] _bgTreeNYaw = new float[20480];
    private readonly float[] _bgTreeNTilt = new float[20480];
    private readonly float[] _bgTreeNHue = new float[20480];
    private readonly float[] _bgTreeNCluster = new float[20480];
    private readonly bool[] _bgTreeSkipped = new bool[20480];
    private bool[] _bgBoulderSkipped = Array.Empty<bool>();

    private static float[][] CreateFloraUploadBuckets(int stride)
    {
        var arr = new float[s_floraBucketSizes.Length][];
        for (int i = 0; i < s_floraBucketSizes.Length; i++)
        {
            arr[i] = new float[s_floraBucketSizes[i] * stride];
        }
        return arr;
    }

    private static int GetFloraBucketIndex(int count, out int capacity)
    {
        for (int i = 0; i < s_floraBucketSizes.Length; i++)
        {
            if (s_floraBucketSizes[i] >= count)
            {
                capacity = s_floraBucketSizes[i];
                return i;
            }
        }
        capacity = s_floraBucketSizes[^1];
        return s_floraBucketSizes.Length - 1;
    }

    private MultiMesh? GetRadialClusterMultiMesh(int layerIdx, byte clusterIdx)
    {
        if ((uint)layerIdx >= (uint)RadialFloraClusterLayerCount || (uint)clusterIdx >= (uint)RadialFloraClusterCount) return null;
        return _radialFloraLayers[layerIdx]?.MultiMeshes[clusterIdx];
    }

    private static void WriteMultiMeshInstance16(
        float[] buffer,
        int floatOffset,
        in Basis basis,
        in GVector3 origin,
        in GColor color)
    {
        GVector3 r0 = basis.Row0;
        GVector3 r1 = basis.Row1;
        GVector3 r2 = basis.Row2;
        buffer[floatOffset + 0] = r0.X;
        buffer[floatOffset + 1] = r0.Y;
        buffer[floatOffset + 2] = r0.Z;
        buffer[floatOffset + 3] = origin.X;
        buffer[floatOffset + 4] = r1.X;
        buffer[floatOffset + 5] = r1.Y;
        buffer[floatOffset + 6] = r1.Z;
        buffer[floatOffset + 7] = origin.Y;
        buffer[floatOffset + 8] = r2.X;
        buffer[floatOffset + 9] = r2.Y;
        buffer[floatOffset + 10] = r2.Z;
        buffer[floatOffset + 11] = origin.Z;
        buffer[floatOffset + 12] = color.R;
        buffer[floatOffset + 13] = color.G;
        buffer[floatOffset + 14] = color.B;
        buffer[floatOffset + 15] = color.A;
    }

    private static void WriteClusterInstance(
        RadialClusterUploadBatch batch,
        int clusterIdx,
        bool useCustomData,
        in Basis basis,
        in GVector3 origin,
        in GColor color,
        in GColor customData = default)
    {
        int localIdx = batch.WriteCursors[clusterIdx];
        int stride = useCustomData ? 20 : 16;
        int floatOffset = batch.Offsets[clusterIdx] + (localIdx * stride);
        if (floatOffset + stride > batch.Data.Length) return;
        batch.WriteCursors[clusterIdx] = localIdx + 1;

        if (useCustomData)
        {
            AaaGrassSystem.WriteMultiMeshInstance(batch.Data, floatOffset / 20, in basis, in origin, in color, in customData);
        }
        else
        {
            WriteMultiMeshInstance16(batch.Data, floatOffset, in basis, in origin, in color);
        }

        ref GVector3 minB = ref batch.MinBounds[clusterIdx];
        ref GVector3 maxB = ref batch.MaxBounds[clusterIdx];
        if (origin.X < minB.X) minB.X = origin.X;
        if (origin.Y < minB.Y) minB.Y = origin.Y;
        if (origin.Z < minB.Z) minB.Z = origin.Z;
        if (origin.X > maxB.X) maxB.X = origin.X;
        if (origin.Y > maxB.Y) maxB.Y = origin.Y;
        if (origin.Z > maxB.Z) maxB.Z = origin.Z;
    }

    private static byte AssignRadialFloraCluster(
        GVector3 pos,
        GVector3 sphereCenter,
        float innerR,
        System.Numerics.Vector3 focusDir,
        System.Numerics.Vector3 t1,
        System.Numerics.Vector3 t2)
    {
        System.Numerics.Vector3 off = new(pos.X - sphereCenter.X, pos.Y - sphereCenter.Y, pos.Z - sphereCenter.Z);
        float lenSq = off.LengthSquared();
        if (lenSq < 1e-6f) return 0;
        float len = MathF.Sqrt(lenSq);
        System.Numerics.Vector3 dir = off / len;
        float dot1 = System.Numerics.Vector3.Dot(dir, t1);
        float dot2 = System.Numerics.Vector3.Dot(dir, t2);
        if ((innerR - len) > 95.0f)
        {
            return (byte)(20 + (dot1 >= 0.0f ? 0 : 1) + (dot2 >= 0.0f ? 0 : 2));
        }
        float arcDist = System.Numerics.Vector3.Distance(dir, focusDir) * innerR;
        if (arcDist <= 240.0f)
        {
            return (byte)((dot1 >= 0.0f ? 0 : 1) + (dot2 >= 0.0f ? 0 : 2));
        }
        float ang = MathF.Atan2(dot2, dot1);
        int wedge = (int)MathF.Floor((ang + MathF.PI) * (4.0f / MathF.PI)) & 7;
        return arcDist <= 680.0f ? (byte)(4 + wedge) : (byte)(12 + wedge);
    }

    private void UploadFloraLayerCluster(int layerIdx, int clusterIdx)
    {
        RadialClusteredFloraLayer? layer = _radialFloraLayers[layerIdx];
        if (layer == null) return;

        RadialClusterUploadBatch batch = layer.LiveBatch;
        int count = batch.Counts[clusterIdx];
        if (count <= 0)
        {
            if (layer.MultiMeshes[clusterIdx] != null)
            {
                layer.MultiMeshes[clusterIdx]!.VisibleInstanceCount = 0;
            }
            if (layer.Instances[clusterIdx] != null && IsInstanceValid(layer.Instances[clusterIdx]))
            {
                layer.Instances[clusterIdx]!.Visible = false;
            }
            return;
        }

        int bucketIdx = GetFloraBucketIndex(count, out int cap);
        int uploadCount = Math.Min(count, cap);
        MultiMesh? mm = layer.MultiMeshes[clusterIdx];
        MultiMeshInstance3D? inst = layer.Instances[clusterIdx];
        if (mm == null || inst == null || !IsInstanceValid(inst))
        {
            mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = layer.UseCustomData,
                InstanceCount = cap,
                VisibleInstanceCount = 0,
                Mesh = layer.Mesh
            };
            inst = new MultiMeshInstance3D
            {
                Name = $"{layer.BaseName}_C{clusterIdx}",
                Multimesh = mm,
                MaterialOverride = layer.Material,
                CastShadow = (layer.CastShadowsNear && clusterIdx < 4)
                    ? GeometryInstance3D.ShadowCastingSetting.On
                    : GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            _radialHollowRoot!.AddChild(inst);
            layer.MultiMeshes[clusterIdx] = mm;
            layer.Instances[clusterIdx] = inst;
        }

        if (mm.InstanceCount != cap)
        {
            mm.InstanceCount = cap;
        }

        int stride = layer.UseCustomData ? 20 : 16;
        float[] bucket = layer.UseCustomData ? s_floraUploadBuckets20[bucketIdx] : s_floraUploadBuckets16[bucketIdx];
        Array.Copy(batch.Data, batch.Offsets[clusterIdx], bucket, 0, uploadCount * stride);
        mm.VisibleInstanceCount = uploadCount;
        GVector3 pad = new(4.0f, 4.0f, 4.0f);
        mm.CustomAabb = new Aabb(batch.MinBounds[clusterIdx] - pad, (batch.MaxBounds[clusterIdx] - batch.MinBounds[clusterIdx]) + pad * 2.0f);
        RenderingServer.MultimeshSetBuffer(mm.GetRid(), bucket);
        _radialFloraCullDirty = true;
    }

    private void StepRadialClusterUploadsWithBudget(double budgetMs)
    {
        if (!_radialClusterUploadPending) return;
        long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        long budgetTicks = (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);

        while (_radialClusterUploadClusterCursor < RadialFloraClusterCount)
        {
            while (_radialClusterUploadLayerCursor < RadialFloraClusterLayerCount)
            {
                UploadFloraLayerCluster(_radialClusterUploadLayerCursor, _radialClusterUploadClusterCursor);
                _radialClusterUploadLayerCursor++;
                if ((System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) >= budgetTicks)
                {
                    return;
                }
            }
            _radialClusterUploadLayerCursor = 0;
            _radialClusterUploadClusterCursor++;
        }

        _radialClusterUploadPending = false;
        _radialFloraCullDirty = true;
    }

    private void UpdateRadialFloraClusterVisibility()
    {
        if (_radialFloraLayers[FloraLayerTreeTrunk] == null) return;
        Camera3D? cam = _cameraController?.Camera ?? GetViewport()?.GetCamera3D();
        if (cam == null) return;

        GVector3 gCamPos = cam.GlobalPosition;
        System.Numerics.Vector3 camPos = new(gCamPos.X, gCamPos.Y, gCamPos.Z);
        GVector3 gCamFwd = -cam.GlobalTransform.Basis.Z.Normalized();
        System.Numerics.Vector3 camFwd = new(gCamFwd.X, gCamFwd.Y, gCamFwd.Z);

        bool moved = _radialFloraCullDirty ||
            !float.IsFinite(_lastFloraCullCamPos.X) ||
            System.Numerics.Vector3.DistanceSquared(camPos, _lastFloraCullCamPos) >= 4.0f ||
            System.Numerics.Vector3.Dot(camFwd, _lastFloraCullCamFwd) < 0.996f;
        if (!moved) return;

        _lastFloraCullCamPos = camPos;
        _lastFloraCullCamFwd = camFwd;
        _radialFloraCullDirty = false;

        Span<Plane> frustum = stackalloc Plane[5];
        ExtractZeroAllocFrustumPlanes(cam, frustum);

        for (int l = 0; l < RadialFloraClusterLayerCount; l++)
        {
            RadialClusteredFloraLayer? layer = _radialFloraLayers[l];
            if (layer == null) continue;
            RadialClusterUploadBatch batch = layer.LiveBatch;

            for (int c = 0; c < RadialFloraClusterCount; c++)
            {
                MultiMeshInstance3D? inst = layer.Instances[c];
                if (inst == null || !IsInstanceValid(inst)) continue;

                if (batch.Counts[c] <= 0)
                {
                    if (inst.Visible) inst.Visible = false;
                    continue;
                }

                System.Numerics.Vector3 center = batch.Centers[c];
                float radius = batch.Radii[c];
                float distToCam = System.Numerics.Vector3.Distance(camPos, center);
                float shadowKeepDist = 92.0f + radius;

                bool vis = true;
                if (distToCam > shadowKeepDist)
                {
                    GVector3 gCenter = new(center.X, center.Y, center.Z);
                    for (int p = 0; p < 5; p++)
                    {
                        if (frustum[p].DistanceTo(gCenter) < -radius)
                        {
                            vis = false;
                            break;
                        }
                    }

                    if (vis && c >= 4 && c < 20 && distToCam > 180.0f + radius)
                    {
                        if (IsSphereOccludedByConcaveHiZ(camPos, center, radius))
                        {
                            vis = false;
                        }
                    }
                }

                if (inst.Visible != vis)
                {
                    inst.Visible = vis;
                }

                if (vis && layer.CastShadowsNear && c >= 20)
                {
                    var wantShadow = distToCam <= shadowKeepDist
                        ? GeometryInstance3D.ShadowCastingSetting.On
                        : GeometryInstance3D.ShadowCastingSetting.Off;
                    if (inst.CastShadow != wantShadow) inst.CastShadow = wantShadow;
                }
            }
        }
    }

    private void BuildRadialFloraStagingBatches(
        RadialFloraField floraField,
        in HollowSphereConfig cfgSnapshot,
        GVector3 focusPlayerPos,
        System.Numerics.Vector3 focusDir,
        bool isProofMode,
        bool useLiveTargets,
        VoxelWorld? world = null)
    {
        float innerR = cfgSnapshot.InnerRadius;
        float waterTableR = innerR + 0.35f;
        GVector3 sphereCenter = new(cfgSnapshot.SphereCenter.X, cfgSnapshot.SphereCenter.Y, cfgSnapshot.SphereCenter.Z);
        System.Numerics.Vector3 sc = cfgSnapshot.SphereCenter;

        System.Numerics.Vector3 capRef = MathF.Abs(focusDir.Y) < 0.9f ? System.Numerics.Vector3.UnitY : System.Numerics.Vector3.UnitX;
        System.Numerics.Vector3 capT1 = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(capRef, focusDir));
        System.Numerics.Vector3 capT2 = System.Numerics.Vector3.Cross(focusDir, capT1);

        Span<MonolithWaterfallAnchor> heroAnchorsForClearance = stackalloc MonolithWaterfallAnchor[3];
        Span<GVector3> heroPlungePoolCenters = stackalloc GVector3[3];
        Span<GVector3> heroPlungePoolFootprints = stackalloc GVector3[3];
        BuildHeroWaterfallAnchors(in cfgSnapshot, sphereCenter, heroAnchorsForClearance);
        for (int h = 0; h < heroAnchorsForClearance.Length; h++)
        {
            ref readonly var hwf = ref heroAnchorsForClearance[h];
            heroPlungePoolCenters[h] = ComputeWaterfallPlungePos(in cfgSnapshot, sphereCenter, hwf.TopPos, hwf.Up, hwf.Forward, hwf.DropHeightMeters, snapToShell: false);
            heroPlungePoolFootprints[h] = ComputeWaterfallPlungePos(in cfgSnapshot, sphereCenter, hwf.TopPos, hwf.Up, hwf.Forward, hwf.DropHeightMeters, snapToShell: true);
        }

        for (int l = 0; l < RadialFloraClusterLayerCount; l++)
        {
            RadialClusteredFloraLayer? layer = _radialFloraLayers[l];
            if (layer == null) continue;
            RadialClusterUploadBatch b = useLiveTargets ? layer.LiveBatch : layer.BgBatch;
            b.ResetCounts();
        }

        RadialClusterUploadBatch GetBatch(int layerIdx)
            => useLiveTargets ? _radialFloraLayers[layerIdx]!.LiveBatch : _radialFloraLayers[layerIdx]!.BgBatch;

        var trees = floraField.AllTrees;
        int activeTreeCount = 0;
        int totalCanopies = 0;
        int totalVines = 0;

        for (int i = 0; i < trees.Length; i++)
        {
            ref readonly RadialTreeInstance t = ref trees[i];
            GVector3 pos = new(t.RootPosition.X, t.RootPosition.Y, t.RootPosition.Z);
            bool skip = ShouldSkipRadialFloraStatic(t.Archetype, pos, sphereCenter, innerR, isProofMode, focusPlayerPos, heroPlungePoolCenters, heroPlungePoolFootprints)
                     || !HasRadialVoxelGroundSupport(world, in cfgSnapshot, t.RootPosition, t.UpDirection);
            if (!skip && t.IsOnHollowEarth)
            {
                System.Numerics.Vector3 sNormal = HollowSphereGenerator.EvaluateSdfNormal(t.RootPosition, in cfgSnapshot);
                float slopeDot = Math.Clamp(System.Numerics.Vector3.Dot(sNormal, t.UpDirection), 0.10f, 1.0f);
                if (t.Archetype is not (RadialFloraArchetype.VolcanicBasaltVent or RadialFloraArchetype.AmethystCrystalSpire or RadialFloraArchetype.TropicalFernCluster) &&
                    slopeDot < 0.35f)
                {
                    skip = true;
                }
                else if (world != null && t.TrunkRadiusMeters >= 0.45f)
                {
                    float slopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (slopeDot * slopeDot))) / slopeDot;
                    System.Numerics.Vector3 tangentSlope = sNormal - (t.UpDirection * System.Numerics.Vector3.Dot(sNormal, t.UpDirection));
                    if (tangentSlope.LengthSquared() > 1e-6f)
                    {
                        System.Numerics.Vector3 downhillDir = System.Numerics.Vector3.Normalize(tangentSlope);
                        float footR = MathF.Min(t.TrunkRadiusMeters, 1.0f);
                        System.Numerics.Vector3 downhillRoot = t.RootPosition + (downhillDir * footR) - (t.UpDirection * (footR * slopeTan));
                        if (!HasRadialVoxelGroundSupport(world, in cfgSnapshot, downhillRoot, t.UpDirection))
                        {
                            skip = true;
                        }
                    }
                }
            }
            _bgTreeSkipped[i] = skip;
            if (skip) continue;

            byte cIdx = AssignRadialFloraCluster(pos, sphereCenter, innerR, focusDir, capT1, capT2);
            _bgTreeClusterIdx[i] = cIdx;
            _bgTreePos[i] = pos;

            switch (t.Archetype)
            {
                case RadialFloraArchetype.MegafaunaHomeTree:
                    activeTreeCount++;
                    GetBatch(FloraLayerTreeTrunk).Counts[cIdx]++;
                    GetBatch(FloraLayerTreeCanopy).Counts[cIdx] += 5;
                    GetBatch(FloraLayerHangingVine).Counts[cIdx] += 4;
                    totalCanopies += 5;
                    totalVines += 4;
                    break;
                case RadialFloraArchetype.SpiralJunglePalm:
                    activeTreeCount++;
                    GetBatch(FloraLayerPalmTrunk).Counts[cIdx]++;
                    GetBatch(FloraLayerTreeCanopy).Counts[cIdx] += 2;
                    totalCanopies += 2;
                    break;
                case RadialFloraArchetype.BioluminescentMushroom:
                    activeTreeCount++;
                    GetBatch(FloraLayerMushroomCap).Counts[cIdx]++;
                    GetBatch(FloraLayerMushroomStem).Counts[cIdx]++;
                    break;
                case RadialFloraArchetype.TropicalFernCluster:
                    GetBatch(FloraLayerFern).Counts[cIdx]++;
                    break;
                case RadialFloraArchetype.AlpineConiferPine:
                    activeTreeCount++;
                    GetBatch(FloraLayerTreeTrunk).Counts[cIdx]++;
                    GetBatch(FloraLayerPineCanopy).Counts[cIdx]++;
                    break;
                case RadialFloraArchetype.GiantRedwoodSpire:
                    activeTreeCount++;
                    GetBatch(FloraLayerTreeTrunk).Counts[cIdx]++;
                    GetBatch(FloraLayerRedwoodCrown).Counts[cIdx]++;
                    break;
                case RadialFloraArchetype.MesaSaguaroCactus:
                    GetBatch(FloraLayerCactus).Counts[cIdx]++;
                    break;
                case RadialFloraArchetype.VolcanicBasaltVent:
                    GetBatch(FloraLayerBasaltVent).Counts[cIdx]++;
                    break;
                case RadialFloraArchetype.AmethystCrystalSpire:
                    GetBatch(FloraLayerCrystalSpire).Counts[cIdx]++;
                    GetBatch(FloraLayerAmethystGeode).Counts[cIdx]++;
                    break;
            }
        }

        // Boulders count
        var boulders = floraField.AllBoulders;
        if (_bgBoulderSkipped.Length < boulders.Length)
        {
            _bgBoulderSkipped = new bool[Math.Max(256, boulders.Length)];
        }
        RadialClusterUploadBatch boulderBatch = GetBatch(FloraLayerSurfaceBoulder);
        for (int i = 0; i < boulders.Length; i++)
        {
            bool skipBoulder = !HasRadialVoxelGroundSupport(world, in cfgSnapshot, boulders[i].Position, boulders[i].UpDirection);
            _bgBoulderSkipped[i] = skipBoulder;
            if (skipBoulder) continue;
            GVector3 bPos = new(boulders[i].Position.X, boulders[i].Position.Y, boulders[i].Position.Z);
            byte cIdx = AssignRadialFloraCluster(bPos, sphereCenter, innerR, focusDir, capT1, capT2);
            boulderBatch.Counts[cIdx]++;
        }

        // Understory evaluation + count
        EvaluateRadialUnderstoryData(floraField, in cfgSnapshot, sphereCenter, innerR, world);
        RadialClusterUploadBatch moundBatch = GetBatch(FloraLayerRootMound);
        RadialClusterUploadBatch smallCactiBatch = GetBatch(FloraLayerSmallCacti);
        RadialClusterUploadBatch smallMushBatch = GetBatch(FloraLayerSmallMushroom);
        RadialClusterUploadBatch dropPodBatch = GetBatch(FloraLayerDropPod);
        for (int i = 0; i < trees.Length; i++)
        {
            if (_bgTreeSkipped[i]) continue;
            byte cIdx = _bgTreeClusterIdx[i];
            if (_understoryHasMound[i]) moundBatch.Counts[cIdx]++;
            if (_understoryCactiCount[i] > 0) smallCactiBatch.Counts[cIdx] += _understoryCactiCount[i];
            if (_understoryMushCount[i] > 0) smallMushBatch.Counts[cIdx] += _understoryMushCount[i];
            if (_understoryPodCount[i] > 0) dropPodBatch.Counts[cIdx] += _understoryPodCount[i];
        }

        // Horizon silhouette candidates (parallelized)
        const int targetCards = HorizonSilhouetteTargetCards;
        const int maxCandidates = HorizonSilhouetteMaxCandidates;
        const float goldenAngle = 2.39996323f;
        float minHorizonDist = innerR >= 1500.0f ? 145.0f : MathF.Max(60.0f, innerR * 0.25f);
        float maxHorizonDist = innerR * 2.15f;
        float minHorizonDistSq = minHorizonDist * minHorizonDist;
        float maxHorizonDistSq = maxHorizonDist * maxHorizonDist;
        float cosMax = Math.Clamp(1.0f - (minHorizonDist * minHorizonDist) / (2.0f * innerR * innerR), -1.0f, 1.0f);
        float cosMin = Math.Clamp(1.0f - (maxHorizonDist * maxHorizonDist) / (2.0f * innerR * innerR), -1.0f, cosMax - 1e-4f);
        ulong baseHSeed = HollowEarthSeedMirror.DeriveSubSeed(cfgSnapshot.Seed, "hollow_horizon_silhouettes"u8);
        HollowSphereConfig cfgCopy = cfgSnapshot;

        Parallel.For(0, maxCandidates, c =>
        {
            _horizonCandValid[c] = false;
            ulong hSeed = HollowEarthSeedMirror.SplitMix64(baseHSeed ^ ((ulong)(c + 1) * 0x9E3779B97F4A7C15UL));
            float t = (c + 0.5f) / maxCandidates;
            float cosTheta = cosMax - t * (cosMax - cosMin);
            float sinTheta = MathF.Sqrt(MathF.Max(0.0f, 1.0f - cosTheta * cosTheta));
            float phi = c * goldenAngle + ((hSeed & 0xFFUL) / 255.0f) * 0.09f;
            System.Numerics.Vector3 dir = System.Numerics.Vector3.Normalize(
                focusDir * cosTheta + (capT1 * MathF.Cos(phi) + capT2 * MathF.Sin(phi)) * sinTheta);

            float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in cfgCopy, dir);
            if (localR > waterTableR) return;

            float horizonSink = innerR >= 1500.0f ? 9.50f : 6.50f;
            GVector3 rootPos = sphereCenter + new GVector3(dir.X * (localR + horizonSink), dir.Y * (localR + horizonSink), dir.Z * (localR + horizonSink));
            float distSq = rootPos.DistanceSquaredTo(focusPlayerPos);
            if (distSq < minHorizonDistSq || distSq > maxHorizonDistSq) return;
            if (IsNearProofCardinalSpawn(rootPos, sphereCenter, innerR, 95.0f)) return;

            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in cfgCopy, dir, out _, out float moist, out _);
            if (biome == HollowBiomeKind.VolcanicBasalt || biome == HollowBiomeKind.SunlitMesa) return;

            System.Numerics.Vector3 surfPos = sc + (dir * localR);
            System.Numerics.Vector3 surfNormal = HollowSphereGenerator.EvaluateSdfNormal(surfPos, in cfgCopy);
            if (System.Numerics.Vector3.Dot(surfNormal, -dir) < 0.72f) return;

            float wFrac = ((hSeed >> 8) & 0xFFFFUL) / 65535.0f;
            float hFrac = ((hSeed >> 24) & 0xFFFFUL) / 65535.0f;
            float yawJitter = (((hSeed >> 40) & 0xFFFFUL) / 65535.0f) * TwoPiTrees;
            float dist = MathF.Sqrt(distSq);
            float farHemisphereT = Math.Clamp((dist - innerR * 0.85f) / MathF.Max(1.0f, innerR * 0.65f), 0.0f, 1.0f);
            float width = innerR >= 1500.0f
                ? Math.Clamp((12.0f + wFrac * 10.0f) * (1.0f + 0.18f * farHemisphereT), 12.0f, 24.0f)
                : (5.0f + wFrac * 5.0f);
            float height = innerR >= 1500.0f
                ? Math.Clamp((20.0f + hFrac * 16.0f) + farHemisphereT * (3.0f + hFrac * 3.0f), 20.0f, 40.0f)
                : (9.0f + hFrac * 10.0f);

            GVector3 up = new GVector3(-dir.X, -dir.Y, -dir.Z).Normalized();
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = right.Cross(up).Normalized();
            Basis orient = new Basis(right, up, fwd).Rotated(up, yawJitter).ScaledLocal(new GVector3(width, height, width));

            GColor col = biome switch
            {
                HollowBiomeKind.AlpinePeaks => new GColor(0.14f, 0.36f, 0.34f),
                HollowBiomeKind.RedwoodHighlands => new GColor(0.14f, 0.34f, 0.24f),
                HollowBiomeKind.AmethystCrystalGrove => new GColor(0.32f, 0.24f, 0.52f),
                _ => (hFrac < 0.34f
                    ? new GColor(0.11f, 0.34f + moist * 0.08f, 0.26f)
                    : (hFrac < 0.68f
                        ? new GColor(0.12f, 0.38f + moist * 0.08f, 0.32f)
                        : new GColor(0.13f, 0.35f + moist * 0.07f, 0.36f)))
            };

            _horizonCandBasis[c] = orient;
            _horizonCandPos[c] = rootPos;
            _horizonCandCol[c] = col;
            _horizonCandValid[c] = true;
        });

        RadialClusterUploadBatch horizonBatch = GetBatch(FloraLayerHorizonSilhouette);
        int horizonPlacedCount = 0;
        for (int c = 0; c < maxCandidates && horizonPlacedCount < targetCards; c++)
        {
            if (!_horizonCandValid[c]) continue;
            byte cIdx = AssignRadialFloraCluster(_horizonCandPos[c], sphereCenter, innerR, focusDir, capT1, capT2);
            horizonBatch.Counts[cIdx]++;
            horizonPlacedCount++;
        }

        // Allocate staging float buffer slices for all 19 layers
        for (int l = 0; l < RadialFloraClusterLayerCount; l++)
        {
            RadialClusteredFloraLayer? layer = _radialFloraLayers[l];
            if (layer == null) continue;
            GetBatch(l).PrepareOffsetsAndCapacity(layer.UseCustomData ? 20 : 16);
        }

        // Prepare harvest slots & fx slot arrays (live or staging)
        int safeFloraCap = Math.Max(1, activeTreeCount);
        RadialFloraHarvestSlot[] targetSlots;
        int targetFloraCount = 0;
        int[] targetLod0Slots;
        int targetLod0Count = 0;
        int[] targetMushSlots;
        int targetMushCount = 0;
        int[] targetAmethystSlots;
        int targetAmethystCount = 0;
        if (useLiveTargets)
        {
            BeginRadialFloraHarvestTracking(safeFloraCap, Math.Max(1, totalCanopies), Math.Max(1, totalVines));
            ResetRadialFloraFxSlots(safeFloraCap);
            targetSlots = _radialFloraSlots;
            targetLod0Slots = _lod0LeafTreeSlots;
            targetMushSlots = _mushroomCapSlots;
            targetAmethystSlots = _amethystCrystalSlots;
        }
        else
        {
            if (_stagingFloraSlots.Length < safeFloraCap) _stagingFloraSlots = new RadialFloraHarvestSlot[safeFloraCap];
            if (_stagingLod0LeafTreeSlots.Length < safeFloraCap) _stagingLod0LeafTreeSlots = new int[safeFloraCap];
            if (_stagingMushroomCapSlots.Length < safeFloraCap) _stagingMushroomCapSlots = new int[safeFloraCap];
            if (_stagingAmethystCrystalSlots.Length < safeFloraCap) _stagingAmethystCrystalSlots = new int[safeFloraCap];
            _stagingActiveFloraCount = 0;
            _stagingLod0LeafTreeSlotCount = 0;
            _stagingMushroomCapSlotCount = 0;
            _stagingAmethystCrystalSlotCount = 0;
            _stagingBasaltVentAnchorCount = 0;
            targetSlots = _stagingFloraSlots;
            targetLod0Slots = _stagingLod0LeafTreeSlots;
            targetMushSlots = _stagingMushroomCapSlots;
            targetAmethystSlots = _stagingAmethystCrystalSlots;
        }

        // Write Horizon Silhouettes
        GColor zeroCustom = default;
        int hWritten = 0;
        for (int c = 0; c < maxCandidates && hWritten < targetCards; c++)
        {
            if (!_horizonCandValid[c]) continue;
            byte cIdx = AssignRadialFloraCluster(_horizonCandPos[c], sphereCenter, innerR, focusDir, capT1, capT2);
            WriteClusterInstance(horizonBatch, cIdx, true, in _horizonCandBasis[c], in _horizonCandPos[c], in _horizonCandCol[c], in zeroCustom);
            hWritten++;
        }

        // Write Surface Boulders
        for (int i = 0; i < boulders.Length; i++)
        {
            if (_bgBoulderSkipped[i]) continue;
            ref readonly RadialSurfaceBoulder b = ref boulders[i];
            GVector3 up = new GVector3(b.UpDirection.X, b.UpDirection.Y, b.UpDirection.Z).Normalized();
            GVector3 fwd = new(b.ForwardDirection.X, b.ForwardDirection.Y, b.ForwardDirection.Z);
            GVector3 right = fwd.Cross(up);
            if (right.LengthSquared() < 1e-6f) right = up.Cross(MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Right);
            right = right.Normalized();
            GVector3 orthoFwd = right.Cross(up).Normalized();
            GVector3 scale = new(MathF.Max(0.15f, b.ScaleMeters.X), MathF.Max(0.15f, b.ScaleMeters.Y), MathF.Max(0.15f, b.ScaleMeters.Z));
            GVector3 pos = new GVector3(b.Position.X, b.Position.Y, b.Position.Z) + up * (scale.Y * 0.44f - b.EmbedDepthMeters);
            byte cIdx = AssignRadialFloraCluster(pos, sphereCenter, innerR, focusDir, capT1, capT2);
            System.Numerics.Vector3 rgb = VoxelColorPalette.GetBaseColor(b.Material);
            float shade = b.IsClusterRock ? 0.91f : 1.03f;
            Basis bBasis = new Basis(right, up, orthoFwd).ScaledLocal(scale);
            GColor bCol = new(Math.Clamp(rgb.X * shade, 0f, 1f), Math.Clamp(rgb.Y * shade, 0f, 1f), Math.Clamp(rgb.Z * shade, 0f, 1f), 1.0f);
            WriteClusterInstance(boulderBatch, cIdx, false, in bBasis, in pos, in bCol);
        }

        // Write Understory clusters
        GColor cactiColor = new(0.24f, 0.52f, 0.24f);
        for (int i = 0; i < trees.Length; i++)
        {
            if (_bgTreeSkipped[i]) continue;
            byte cIdx = _bgTreeClusterIdx[i];

            if (_understoryHasMound[i])
            {
                Transform3D mXf = _understoryMoundXf[i];
                WriteClusterInstance(moundBatch, cIdx, false, in mXf.Basis, in mXf.Origin, in _understoryMoundCol[i]);
            }
            byte cc = _understoryCactiCount[i];
            if (cc > 0)
            {
                int baseOff = i * 3;
                for (int c = 0; c < cc; c++)
                {
                    Transform3D cXf = _understoryCactiXf[baseOff + c];
                    WriteClusterInstance(smallCactiBatch, cIdx, false, in cXf.Basis, in cXf.Origin, in cactiColor);
                }
            }
            byte mc = _understoryMushCount[i];
            if (mc > 0)
            {
                int mushOff = i * 4;
                GColor mcCol = _understoryMushCol[i];
                for (int m = 0; m < mc; m++)
                {
                    Transform3D mXf = _understoryMushXf[mushOff + m];
                    WriteClusterInstance(smallMushBatch, cIdx, false, in mXf.Basis, in mXf.Origin, in mcCol);
                }
            }
            byte pc = _understoryPodCount[i];
            if (pc > 0)
            {
                int podOff = i * 2;
                GColor pcCol = _understoryPodCol[i];
                for (int d = 0; d < pc; d++)
                {
                    Transform3D pXf = _understoryPodXf[podOff + d];
                    WriteClusterInstance(dropPodBatch, cIdx, false, in pXf.Basis, in pXf.Origin, in pcCol);
                }
            }
        }

        // Write Trees, Canopies, Vines, Mushrooms, Ferns, Pines, Redwoods, Cacti, Vents, Crystals, Geodes
        RadialClusterUploadBatch trunkBatch = GetBatch(FloraLayerTreeTrunk);
        RadialClusterUploadBatch palmBatch = GetBatch(FloraLayerPalmTrunk);
        RadialClusterUploadBatch canopyBatch = GetBatch(FloraLayerTreeCanopy);
        RadialClusterUploadBatch mushCapBatch = GetBatch(FloraLayerMushroomCap);
        RadialClusterUploadBatch mushStemBatch = GetBatch(FloraLayerMushroomStem);
        RadialClusterUploadBatch fernBatch = GetBatch(FloraLayerFern);
        RadialClusterUploadBatch vineBatch = GetBatch(FloraLayerHangingVine);
        RadialClusterUploadBatch pineBatch = GetBatch(FloraLayerPineCanopy);
        RadialClusterUploadBatch redwoodBatch = GetBatch(FloraLayerRedwoodCrown);
        RadialClusterUploadBatch cactusBatch = GetBatch(FloraLayerCactus);
        RadialClusterUploadBatch ventBatch = GetBatch(FloraLayerBasaltVent);
        RadialClusterUploadBatch crystalBatch = GetBatch(FloraLayerCrystalSpire);
        RadialClusterUploadBatch geodeBatch = GetBatch(FloraLayerAmethystGeode);

        for (int i = 0; i < trees.Length; i++)
        {
            if (_bgTreeSkipped[i]) continue;
            ref readonly RadialTreeInstance t = ref trees[i];
            byte cIdx = _bgTreeClusterIdx[i];
            GVector3 rootPos = _bgTreePos[i];

            GVector3 up = new(t.UpDirection.X, t.UpDirection.Y, t.UpDirection.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            up = up.Normalized();

            GVector3 fwd = new(t.ForwardDirection.X, t.ForwardDirection.Y, t.ForwardDirection.Z);
            if (fwd.LengthSquared() < 1e-6f || MathF.Abs(fwd.Normalized().Dot(up)) > 0.98f)
            {
                fwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Forward;
            }
            GVector3 baseRight = fwd.Cross(up).Normalized();
            GVector3 baseFwd = up.Cross(baseRight).Normalized();

            SampleFloraVariation(rootPos, out float nYaw, out float nTilt, out float nHue, out float nCluster);

            float yawAngle = (nYaw * TwoPiTrees) + (t.ColorHue01 * 1.9f);
            float cosY = MathF.Cos(yawAngle);
            float sinY = MathF.Sin(yawAngle);
            GVector3 yawRight = (baseRight * cosY + baseFwd * sinY).Normalized();
            GVector3 yawFwd = up.Cross(yawRight).Normalized();

            float maxTilt = t.Archetype switch
            {
                RadialFloraArchetype.SpiralJunglePalm => 0.22f,
                RadialFloraArchetype.MegafaunaHomeTree => 0.12f,
                RadialFloraArchetype.BioluminescentMushroom => 0.16f,
                _ => 0.14f
            };
            float tiltAngle = (nTilt - 0.5f) * 2.0f * maxTilt;
            float tiltAzimuth = nCluster * TwoPiTrees;
            GVector3 tiltDir = (yawRight * MathF.Cos(tiltAzimuth) + yawFwd * MathF.Sin(tiltAzimuth)).Normalized();
            GVector3 tiltedUp = (up * MathF.Cos(tiltAngle) + tiltDir * MathF.Sin(tiltAngle)).Normalized();
            GVector3 right = yawFwd.Cross(tiltedUp).Normalized();
            GVector3 orthoFwd = right.Cross(tiltedUp).Normalized();
            Basis orient = new(right, tiltedUp, orthoFwd);

            float trunkScaleXZ = MathF.Max(0.28f, (t.TrunkRadiusMeters / 0.42f) * (0.86f + nCluster * 0.34f));
            float trunkHeight = MathF.Max(1.2f, t.HeightMeters * (0.70f + nTilt * 0.10f));
            float canopyR = MathF.Max(0.95f, t.CanopyRadiusMeters * (0.94f + nCluster * 0.32f));

            float slopeTan = 0.25f;
            if (t.IsOnHollowEarth)
            {
                System.Numerics.Vector3 sNormal = HollowSphereGenerator.EvaluateSdfNormal(t.RootPosition, in cfgCopy);
                float slopeDot = Math.Clamp(System.Numerics.Vector3.Dot(sNormal, t.UpDirection), 0.15f, 1.0f);
                slopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (slopeDot * slopeDot))) / slopeDot;
            }
            float slopeSink = Math.Clamp((t.TrunkRadiusMeters * slopeTan) + 0.12f, 0.12f, 2.50f);

            if (t.Archetype == RadialFloraArchetype.TropicalFernCluster)
            {
                float fernSpread = Math.Clamp(t.CanopyRadiusMeters * (0.88f + nCluster * 0.28f), 0.38f, 6.2f);
                float fernHeight = Math.Clamp(t.HeightMeters * (0.96f + nTilt * 0.22f), 0.42f, 6.8f);
                float fernEmbed = Math.Clamp(fernHeight * 0.08f, 0.04f, 0.24f) + Math.Clamp(slopeSink, 0.08f, fernHeight * 0.35f);
                GVector3 fernRoot = rootPos - tiltedUp * fernEmbed;
                Basis fernBasis = orient.ScaledLocal(new GVector3(fernSpread, fernHeight, fernSpread));
                GColor fCol = EvaluateFloraPaletteColor(nHue, t.ColorHue01, t.Bioluminescence01, isAccentViolet: nCluster > 0.86f || t.ColorHue01 > 0.75f);
                int fernSlot = fernBatch.WriteCursors[cIdx];
                WriteClusterInstance(fernBatch, cIdx, false, in fernBasis, in fernRoot, in fCol);
                RegisterRadialFloraHarvestSlotInto(targetSlots, ref targetFloraCount, cIdx, i, in t, tiltedUp, trunkHeight, MathF.Max(0.45f, fernSpread), -1, default, 0, 0, 0, 0, -1, fernSlot, new Transform3D(fernBasis, fernRoot), fCol);
                continue;
            }

            if (t.Archetype == RadialFloraArchetype.MesaSaguaroCactus)
            {
                float cScaleXZ = MathF.Max(0.45f, (t.TrunkRadiusMeters / 0.32f) * (0.88f + nCluster * 0.28f));
                float cactusEmbed = Math.Clamp(t.HeightMeters * 0.26f, 1.45f, 2.05f) + slopeSink;
                GVector3 cactusRoot = rootPos - tiltedUp * cactusEmbed;
                float cactusH = t.HeightMeters + cactusEmbed * 0.65f;
                Basis cactusBasis = orient.ScaledLocal(new GVector3(cScaleXZ, cactusH, cScaleXZ));
                GColor cCol = new(0.24f + nHue * 0.12f, 0.48f + nCluster * 0.14f, 0.18f + nTilt * 0.06f);
                int cactusSlot = cactusBatch.WriteCursors[cIdx];
                WriteClusterInstance(cactusBatch, cIdx, false, in cactusBasis, in cactusRoot, in cCol);
                RegisterRadialFloraHarvestSlotInto(targetSlots, ref targetFloraCount, cIdx, i, in t, tiltedUp, cactusH, canopyR, -1, default, 0, 0, 0, 0, -1, cactusSlot, new Transform3D(cactusBasis, cactusRoot), cCol);
                continue;
            }

            if (t.Archetype == RadialFloraArchetype.VolcanicBasaltVent)
            {
                float vScaleXZ = MathF.Max(0.65f, t.TrunkRadiusMeters * (1.25f + nCluster * 0.40f));
                float ventEmbed = Math.Clamp(t.HeightMeters * 0.24f, 1.45f, 2.15f) + slopeSink;
                GVector3 ventRoot = rootPos - tiltedUp * ventEmbed;
                float ventH = t.HeightMeters + ventEmbed * 0.55f;
                Basis ventBasis = orient.ScaledLocal(new GVector3(vScaleXZ, ventH, vScaleXZ));
                GColor vCol = new(0.26f + nHue * 0.08f, 0.22f + nTilt * 0.06f, 0.24f + nCluster * 0.06f);
                int ventSlot = ventBatch.WriteCursors[cIdx];
                WriteClusterInstance(ventBatch, cIdx, false, in ventBasis, in ventRoot, in vCol);
                if (useLiveTargets) RegisterRadialBasaltVentAnchorInto(ref _basaltVentAnchors, ref _basaltVentAnchorCount, ventRoot, tiltedUp, ventH, vScaleXZ);
                else RegisterRadialBasaltVentAnchorInto(ref _stagingBasaltVentAnchors, ref _stagingBasaltVentAnchorCount, ventRoot, tiltedUp, ventH, vScaleXZ);
                RegisterRadialFloraHarvestSlotInto(targetSlots, ref targetFloraCount, cIdx, i, in t, tiltedUp, ventH, canopyR, -1, default, 0, 0, 0, 0, -1, ventSlot, new Transform3D(ventBasis, ventRoot), vCol);
                continue;
            }

            if (t.Archetype == RadialFloraArchetype.AmethystCrystalSpire)
            {
                float xScaleXZ = MathF.Max(0.55f, t.TrunkRadiusMeters * (1.15f + nCluster * 0.35f));
                float crystalEmbed = Math.Clamp(t.HeightMeters * 0.24f, 1.45f, 2.15f) + slopeSink;
                GVector3 crystalRoot = rootPos - tiltedUp * crystalEmbed;
                float crystalH = t.HeightMeters + crystalEmbed * 0.55f;
                Basis crystalBasis = orient.ScaledLocal(new GVector3(xScaleXZ, crystalH, xScaleXZ));
                GColor xCol = nHue < 0.55f
                    ? new GColor(0.62f + nCluster * 0.16f, 0.24f + nTilt * 0.10f, 0.94f)
                    : new GColor(0.46f + nCluster * 0.14f, 0.34f + nTilt * 0.12f, 0.96f);
                int crystalSlot = crystalBatch.WriteCursors[cIdx];
                WriteClusterInstance(crystalBatch, cIdx, false, in crystalBasis, in crystalRoot, in xCol);
                Basis geodeBasis = orient.ScaledLocal(new GVector3(xScaleXZ * 1.18f, MathF.Max(0.75f, crystalH * 0.42f), xScaleXZ * 1.18f));
                GVector3 geodePos = rootPos - tiltedUp * (0.14f + slopeSink);
                GColor geodeCol = new(0.24f + nHue * 0.08f, 0.18f + nTilt * 0.06f, 0.34f + nCluster * 0.10f);
                WriteClusterInstance(geodeBatch, cIdx, false, in geodeBasis, in geodePos, in geodeCol);
                RegisterRadialFloraHarvestSlotInto(targetSlots, ref targetFloraCount, cIdx, i, in t, tiltedUp, crystalH, canopyR, -1, default, 0, 0, 0, 0, -1, crystalSlot, new Transform3D(crystalBasis, crystalRoot), xCol);
                if (targetFloraCount > 0 && targetSlots[targetFloraCount - 1].TreeIndex == i)
                    RegisterRadialFloraFxSlotInto(targetFloraCount - 1, t.Archetype, targetLod0Slots, ref targetLod0Count, targetMushSlots, ref targetMushCount, targetAmethystSlots, ref targetAmethystCount);
                continue;
            }

            if (t.Archetype == RadialFloraArchetype.BioluminescentMushroom)
            {
                float stemEmbed = Math.Clamp(t.HeightMeters * 0.25f, 1.25f, 1.85f) + slopeSink;
                rootPos -= tiltedUp * stemEmbed;
                trunkHeight += stemEmbed * 0.55f;
                Basis stemBasis = orient.ScaledLocal(new GVector3(trunkScaleXZ, trunkHeight, trunkScaleXZ));
                GColor stemCol = new(0.85f, 0.78f, 0.94f);
                GColor stemCustom = new(1.0f, nHue, 0.0f, 1.0f);
                int stemSlot = mushStemBatch.WriteCursors[cIdx];
                WriteClusterInstance(mushStemBatch, cIdx, true, in stemBasis, in rootPos, in stemCol, in stemCustom);

                float capR = MathF.Min(2.2f, canopyR * (0.95f + nCluster * 0.28f));
                Basis capBasis = orient.ScaledLocal(new GVector3(capR, capR * (0.44f + nTilt * 0.14f), capR));
                GVector3 capPos = rootPos + tiltedUp * (trunkHeight * 0.96f);
                GColor mCol;
                if (t.ColorHue01 > 0.75f)
                    mCol = nHue < 0.55f ? new GColor(0.76f, 0.28f, 0.96f) : new GColor(0.58f, 0.26f, 0.92f);
                else if (t.ColorHue01 >= 0.48f)
                    mCol = nHue < 0.55f ? new GColor(0.12f, 0.76f, 0.94f) : new GColor(0.18f, 0.60f, 0.92f);
                else
                {
                    float bioMix = MathF.Min(1.0f, 0.45f * t.ColorHue01 + 0.55f * nHue);
                    mCol = bioMix switch
                    {
                        < 0.34f => new GColor(0.12f, 0.92f, 0.96f),
                        < 0.70f => new GColor(0.86f, 0.24f, 0.92f),
                        _ => new GColor(0.24f, 0.88f, 0.62f)
                    };
                }
                int mushCapSlot = mushCapBatch.WriteCursors[cIdx];
                WriteClusterInstance(mushCapBatch, cIdx, false, in capBasis, in capPos, in mCol);
                RegisterRadialFloraHarvestSlotInto(targetSlots, ref targetFloraCount, cIdx, i, in t, tiltedUp, trunkHeight, capR, stemSlot, new Transform3D(stemBasis, rootPos), 0, 0, 0, 0, mushCapSlot, -1, new Transform3D(capBasis, capPos), mCol);
                if (targetFloraCount > 0 && targetSlots[targetFloraCount - 1].TreeIndex == i)
                    RegisterRadialFloraFxSlotInto(targetFloraCount - 1, t.Archetype, targetLod0Slots, ref targetLod0Count, targetMushSlots, ref targetMushCount, targetAmethystSlots, ref targetAmethystCount);
                continue;
            }

            float trunkEmbed = Math.Clamp(MathF.Max(1.45f, t.TrunkRadiusMeters * 2.15f), 1.45f, 2.20f) + slopeSink;
            rootPos -= tiltedUp * trunkEmbed;
            trunkHeight += trunkEmbed * 0.55f;
            bool isPaleSilverBirch = t.Archetype == RadialFloraArchetype.MegafaunaHomeTree && (nHue > 0.68f || t.ColorHue01 > 0.68f);
            float barkStyle = t.Archetype switch
            {
                RadialFloraArchetype.AlpineConiferPine => 0.67f,
                RadialFloraArchetype.SpiralJunglePalm => 1.00f,
                _ => isPaleSilverBirch ? 0.33f : 0.00f
            };
            GColor trunkCol = t.Archetype switch
            {
                RadialFloraArchetype.GiantRedwoodSpire => new GColor(0.42f + nHue * 0.10f, 0.19f + nTilt * 0.06f, 0.13f + nCluster * 0.05f),
                RadialFloraArchetype.AlpineConiferPine => new GColor(0.38f + nHue * 0.10f, 0.28f + nTilt * 0.07f, 0.21f + nCluster * 0.05f),
                RadialFloraArchetype.SpiralJunglePalm => new GColor(0.44f + nHue * 0.10f, 0.36f + nTilt * 0.07f, 0.24f + nCluster * 0.05f),
                _ => isPaleSilverBirch
                    ? new GColor(0.74f + nHue * 0.12f, 0.70f + nTilt * 0.10f, 0.64f + nCluster * 0.08f)
                    : new GColor(0.36f + nHue * 0.12f, 0.24f + nTilt * 0.08f, 0.17f + nCluster * 0.07f)
            };

            if (t.Archetype == RadialFloraArchetype.SpiralJunglePalm)
            {
                float palmScaleXZ = MathF.Max(0.32f, (t.TrunkRadiusMeters / 0.26f) * (0.86f + nCluster * 0.28f));
                float palmHeight = MathF.Max(2.2f, t.HeightMeters * (0.82f + nTilt * 0.12f));
                Basis palmBasis = orient.ScaledLocal(new GVector3(palmScaleXZ, palmHeight, palmScaleXZ));
                Transform3D palmTrunkXf = new(palmBasis, rootPos);
                int assignedPalmSlot = palmBatch.WriteCursors[cIdx];
                GColor palmCustom = new(barkStyle, nCluster, 0.0f, 0.0f);
                WriteClusterInstance(palmBatch, cIdx, true, in palmBasis, in rootPos, in trunkCol, in palmCustom);

                System.Numerics.Vector3 palmDir = new(t.RootPosition.X - sc.X, t.RootPosition.Y - sc.Y, t.RootPosition.Z - sc.Z);
                HollowBiomeKind palmBiome = HollowSphereGenerator.EvaluateBiomeAt(in cfgCopy, palmDir, out _, out _, out _);
                float palmInwardH = innerR - palmDir.Length();
                GColor pCol = EvaluateCanopyTintColor(nHue, t.ColorHue01, t.Bioluminescence01, warmShift: nCluster > 0.65f, palmBiome, palmInwardH);
                int slotCanopyStart = canopyBatch.WriteCursors[cIdx];
                GVector3 canopyTop = palmTrunkXf * PalmTrunkLocalApex;
                Basis canopyBasis0 = orient.ScaledLocal(new GVector3(canopyR * 1.10f, canopyR * 0.60f, canopyR * 1.10f));
                WriteClusterInstance(canopyBatch, cIdx, false, in canopyBasis0, in canopyTop, in pCol);

                float crownRot = 1.45f + nYaw * 2.0f;
                Basis upperOrient = RotateBasisAroundUp(orient, tiltedUp, crownRot);
                GVector3 upperOffset = (right * MathF.Cos(crownRot) + orthoFwd * MathF.Sin(crownRot)) * (canopyR * 0.16f);
                Basis canopyBasis1 = upperOrient.ScaledLocal(new GVector3(canopyR * 0.78f, canopyR * 0.54f, canopyR * 0.78f));
                GVector3 upperPos = canopyTop + tiltedUp * (canopyR * 0.36f) + upperOffset;
                GColor pColLight = pCol.Lightened(0.08f);
                WriteClusterInstance(canopyBatch, cIdx, false, in canopyBasis1, in upperPos, in pColLight);

                RegisterRadialFloraHarvestSlotInto(targetSlots, ref targetFloraCount, cIdx, i, in t, tiltedUp, palmHeight, canopyR, -1, palmTrunkXf, slotCanopyStart, canopyBatch.WriteCursors[cIdx] - slotCanopyStart, 0, 0, -1, assignedPalmSlot, palmTrunkXf, pCol);
                if (targetFloraCount > 0 && targetSlots[targetFloraCount - 1].TreeIndex == i)
                    RegisterRadialFloraFxSlotInto(targetFloraCount - 1, t.Archetype, targetLod0Slots, ref targetLod0Count, targetMushSlots, ref targetMushCount, targetAmethystSlots, ref targetAmethystCount);
                continue;
            }

            Basis trunkBasis = orient.ScaledLocal(new GVector3(trunkScaleXZ, trunkHeight, trunkScaleXZ));
            Transform3D trunkXf = new(trunkBasis, rootPos);
            int assignedTrunkSlot = trunkBatch.WriteCursors[cIdx];
            GColor trunkCustom = new(barkStyle, nCluster, 0.0f, 0.0f);
            WriteClusterInstance(trunkBatch, cIdx, true, in trunkBasis, in rootPos, in trunkCol, in trunkCustom);

            if (t.Archetype == RadialFloraArchetype.MegafaunaHomeTree)
            {
                System.Numerics.Vector3 treeDir = new(t.RootPosition.X - sc.X, t.RootPosition.Y - sc.Y, t.RootPosition.Z - sc.Z);
                HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in cfgCopy, treeDir, out _, out _, out _);
                float inwardH = innerR - treeDir.Length();
                GColor cColMain = EvaluateCanopyTintColor(nHue, t.ColorHue01, t.Bioluminescence01, warmShift: false, biome, inwardH);
                GColor cColCrown = EvaluateCanopyTintColor(MathF.Abs(nHue - 0.25f), t.ColorHue01, MathF.Min(1.0f, t.Bioluminescence01 + 0.25f), warmShift: true, biome, inwardH);
                int slotCanopyStart = canopyBatch.WriteCursors[cIdx];
                int slotVineStart = vineBatch.WriteCursors[cIdx];

                for (int tier = 0; tier < 3; tier++)
                {
                    float tierScale = 1.16f - (tier * 0.24f);
                    float tierY = trunkHeight * (0.72f + tier * 0.18f);
                    float tierRot = tier * 1.38f + nCluster * 0.9f;
                    Basis tierOrient = RotateBasisAroundUp(orient, tiltedUp, tierRot);
                    GVector3 radialJostle = (right * MathF.Cos(tierRot) + orthoFwd * MathF.Sin(tierRot)) * (canopyR * 0.12f * tier);
                    Basis tierBasis = tierOrient.ScaledLocal(new GVector3(canopyR * tierScale, canopyR * 0.58f * tierScale, canopyR * tierScale));
                    GVector3 tierPos = rootPos + tiltedUp * tierY + radialJostle;
                    GColor tierCol = tier == 2 ? cColCrown : cColMain;
                    WriteClusterInstance(canopyBatch, cIdx, false, in tierBasis, in tierPos, in tierCol);
                }

                for (int sub = 0; sub < 2; sub++)
                {
                    float subAngle = yawAngle + sub * 2.95f + 0.75f;
                    GVector3 subOffset = (right * MathF.Cos(subAngle) + orthoFwd * MathF.Sin(subAngle)) * (canopyR * 1.24f);
                    float subY = trunkHeight * (0.64f + sub * 0.18f);
                    float subScale = canopyR * (0.58f - sub * 0.06f);
                    Basis subOrient = RotateBasisAroundUp(orient, tiltedUp, subAngle);
                    Basis subBasis = subOrient.ScaledLocal(new GVector3(subScale, subScale * 0.58f, subScale));
                    GVector3 subPos = rootPos + tiltedUp * subY + subOffset;
                    GColor subCol = sub == 1 ? cColCrown : cColMain;
                    WriteClusterInstance(canopyBatch, cIdx, false, in subBasis, in subPos, in subCol);
                }

                for (int v = 0; v < 4; v++)
                {
                    float vAngle = yawAngle + v * (TwoPiTrees * 0.25f) + nTilt * 0.9f;
                    GVector3 radialDir = (right * MathF.Cos(vAngle) + orthoFwd * MathF.Sin(vAngle)).Normalized();
                    GVector3 radialOff = radialDir * (canopyR * (0.46f + 0.16f * ((v & 1) == 0 ? 1.0f : 0.6f)));
                    float vineLen = trunkHeight * (0.44f + 0.14f * ((v % 3) * 0.5f));
                    GVector3 vineTop = rootPos + tiltedUp * (trunkHeight * 0.78f) + radialOff;
                    Basis vineOrient = RotateBasisAroundUp(orient, tiltedUp, vAngle);
                    Basis vineBasis = vineOrient.ScaledLocal(new GVector3(1.15f, vineLen, 1.15f));
                    float vineTone = Math.Clamp(0.5f * nHue + 0.5f * ((v & 1) == 0 ? 0.25f : 0.78f), 0.0f, 1.0f);
                    GColor vCol = t.ColorHue01 > 0.75f
                        ? new GColor(0.36f + 0.12f * vineTone, 0.16f + 0.06f * vineTone, 0.56f + 0.14f * vineTone)
                        : (t.ColorHue01 >= 0.48f
                            ? new GColor(0.08f + 0.04f * vineTone, 0.34f + 0.08f * vineTone, 0.48f + 0.10f * vineTone)
                            : ((v & 1) == 0
                                ? new GColor(0.12f + 0.04f * vineTone, 0.30f + 0.05f * vineTone, 0.14f + 0.02f * vineTone)
                                : new GColor(0.16f + 0.04f * vineTone, 0.33f + 0.05f * vineTone, 0.15f + 0.03f * vineTone)));
                    WriteClusterInstance(vineBatch, cIdx, false, in vineBasis, in vineTop, in vCol);
                }

                RegisterRadialFloraHarvestSlotInto(targetSlots, ref targetFloraCount, cIdx, i, in t, tiltedUp, trunkHeight, canopyR, assignedTrunkSlot, trunkXf, slotCanopyStart, canopyBatch.WriteCursors[cIdx] - slotCanopyStart, slotVineStart, vineBatch.WriteCursors[cIdx] - slotVineStart, -1, -1, default, cColMain);
                if (targetFloraCount > 0 && targetSlots[targetFloraCount - 1].TreeIndex == i)
                    RegisterRadialFloraFxSlotInto(targetFloraCount - 1, t.Archetype, targetLod0Slots, ref targetLod0Count, targetMushSlots, ref targetMushCount, targetAmethystSlots, ref targetAmethystCount);
            }
            else if (t.Archetype == RadialFloraArchetype.AlpineConiferPine)
            {
                float pineW = canopyR * (1.05f + nCluster * 0.25f);
                float pineH = MathF.Max(3.2f, t.HeightMeters * 0.76f);
                GVector3 crownPos = rootPos + tiltedUp * (t.HeightMeters * 0.28f + trunkEmbed * 0.55f);
                Basis pineBasis = orient.ScaledLocal(new GVector3(pineW, pineH, pineW));
                GColor pineCol = new(0.14f + nHue * 0.08f, 0.34f + nCluster * 0.12f, 0.24f + nTilt * 0.08f);
                int pineSlot = pineBatch.WriteCursors[cIdx];
                WriteClusterInstance(pineBatch, cIdx, false, in pineBasis, in crownPos, in pineCol);
                RegisterRadialFloraHarvestSlotInto(targetSlots, ref targetFloraCount, cIdx, i, in t, tiltedUp, trunkHeight, canopyR, assignedTrunkSlot, trunkXf, 0, 0, 0, 0, -1, pineSlot, new Transform3D(pineBasis, crownPos), pineCol);
                if (targetFloraCount > 0 && targetSlots[targetFloraCount - 1].TreeIndex == i)
                    RegisterRadialFloraFxSlotInto(targetFloraCount - 1, t.Archetype, targetLod0Slots, ref targetLod0Count, targetMushSlots, ref targetMushCount, targetAmethystSlots, ref targetAmethystCount);
            }
            else if (t.Archetype == RadialFloraArchetype.GiantRedwoodSpire)
            {
                float rwW = canopyR * (1.15f + nCluster * 0.22f);
                float rwH = MathF.Max(8.0f, t.HeightMeters * 0.64f);
                GVector3 crownPos = rootPos + tiltedUp * (t.HeightMeters * 0.38f + trunkEmbed * 0.55f);
                Basis rwBasis = orient.ScaledLocal(new GVector3(rwW, rwH, rwW));
                GColor rwCol = new(0.14f + nHue * 0.08f, 0.38f + nCluster * 0.12f, 0.14f + nTilt * 0.06f);
                int rwSlot = redwoodBatch.WriteCursors[cIdx];
                WriteClusterInstance(redwoodBatch, cIdx, false, in rwBasis, in crownPos, in rwCol);
                RegisterRadialFloraHarvestSlotInto(targetSlots, ref targetFloraCount, cIdx, i, in t, tiltedUp, trunkHeight, canopyR, assignedTrunkSlot, trunkXf, 0, 0, 0, 0, -1, rwSlot, new Transform3D(rwBasis, crownPos), rwCol);
                if (targetFloraCount > 0 && targetSlots[targetFloraCount - 1].TreeIndex == i)
                    RegisterRadialFloraFxSlotInto(targetFloraCount - 1, t.Archetype, targetLod0Slots, ref targetLod0Count, targetMushSlots, ref targetMushCount, targetAmethystSlots, ref targetAmethystCount);
            }
        }

        for (int l = 0; l < RadialFloraClusterLayerCount; l++)
        {
            if (_radialFloraLayers[l] == null) continue;
            GetBatch(l).FinalizeBounds();
        }

        if (useLiveTargets)
        {
            _radialActiveFloraCount = targetFloraCount;
            _lod0LeafTreeSlotCount = targetLod0Count;
            _mushroomCapSlotCount = targetMushCount;
            _amethystCrystalSlotCount = targetAmethystCount;
            _amethystSlotsScanned = true;
            CompleteRadialFloraHarvestTracking();
        }
        else
        {
            _stagingActiveFloraCount = targetFloraCount;
            _stagingLod0LeafTreeSlotCount = targetLod0Count;
            _stagingMushroomCapSlotCount = targetMushCount;
            _stagingAmethystCrystalSlotCount = targetAmethystCount;
        }
    }

    private void CommitRadialFloraStagingBatchesToLive()
    {
        for (int l = 0; l < RadialFloraClusterLayerCount; l++)
        {
            RadialClusteredFloraLayer? layer = _radialFloraLayers[l];
            if (layer == null) continue;
            (layer.LiveBatch, layer.BgBatch) = (layer.BgBatch, layer.LiveBatch);
        }

        (_radialFloraSlots, _stagingFloraSlots) = (_stagingFloraSlots, _radialFloraSlots);
        _radialActiveFloraCount = _stagingActiveFloraCount;
        _radialActiveFallingCount = 0;
        while (_radialFloraVisualUpdates.TryDequeue(out _)) { }
        while (_radialFloraFeedbackQueue.TryDequeue(out _)) { }
        CompleteRadialFloraHarvestTracking();
        CommitStagingFloraFxToLive();

        _radialClusterUploadPending = true;
        _radialClusterUploadClusterCursor = 0;
        _radialClusterUploadLayerCursor = 0;
    }

    private static bool ShouldSkipRadialFloraStatic(
        RadialFloraArchetype archetype,
        GVector3 pos,
        GVector3 sphereCenter,
        float innerR,
        bool isProofMode,
        GVector3 proofPlayerPos,
        ReadOnlySpan<GVector3> heroPlungePoolCenters,
        ReadOnlySpan<GVector3> heroPlungePoolFootprints)
    {
        float clearance = GetProofCardinalClearance(archetype);
        if (clearance > 0.0f && IsNearProofCardinalSpawn(pos, sphereCenter, innerR, clearance))
        {
            return true;
        }
        if (isProofMode && IsTallOrWideProofFlora(archetype) && pos.DistanceSquaredTo(proofPlayerPos) < (7.0f * 7.0f))
        {
            return true;
        }
        return IsNearHeroPlungePool(pos, heroPlungePoolCenters, 22.0f) ||
               IsNearHeroPlungePool(pos, heroPlungePoolFootprints, 22.0f);
    }
}
