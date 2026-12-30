using System;
using System.Runtime.InteropServices;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// 6-face Cube-to-Sphere Multi-LOD Quadtree for distant Radial Hollow Earth terrain (&gt;104m out to kilometers)
/// plus camera-frustum &amp; underground-depth occlusion culling for active 16x16x16 voxel chunks.
/// Uses preallocated pooled 17x17 patches with radial skirts (zero T-junction cracks) and 0-byte steady-state GC.
/// </summary>
public partial class MainWorld
{
    private const int FarLodGridSize = 17;
    private const int FarLodGridVertCount = FarLodGridSize * FarLodGridSize;
    private const int FarLodSkirtVertCount = FarLodGridSize * 4;
    private const int FarLodTotalVertCount = FarLodGridVertCount + FarLodSkirtVertCount;
    private const int FarLodMaxNodes = 1024;
    private const int FarLodMaxLeafSlots = 160;
    private const int FarLodMaxBuildsPerFrame = 2;
    private const int FarLodWarmupBuildsPerFrame = 24;

    private struct FarLodNode
    {
        public int Face;
        public int Level;
        public float UMin, UMax, VMin, VMax;
        public int FirstChild;
        public SVector3 Center;
        public SVector3 CenterNormal;
        public float BoundingRadius;
        public int SlotIndex;
    }

    private sealed class FarLodPatchSlot
    {
        public MeshInstance3D Instance = null!;
        public Rid MeshRid;
        public int NodeIndex = -1;
        public int LastFrameSeen = -1;
    }

    private static readonly SVector3[] s_farLodFaceNormals =
    [
        SVector3.UnitX, -SVector3.UnitX, SVector3.UnitY, -SVector3.UnitY, SVector3.UnitZ, -SVector3.UnitZ
    ];
    private static readonly SVector3[] s_farLodFaceU =
    [
        SVector3.UnitZ, -SVector3.UnitZ, SVector3.UnitX, SVector3.UnitX, -SVector3.UnitX, SVector3.UnitX
    ];
    private static readonly SVector3[] s_farLodFaceV =
    [
        SVector3.UnitY, SVector3.UnitY, SVector3.UnitZ, -SVector3.UnitZ, SVector3.UnitY, SVector3.UnitY
    ];

    private readonly FarLodNode[] _farLodNodes = new FarLodNode[FarLodMaxNodes];
    private int _farLodNodeCount;
    private readonly FarLodPatchSlot[] _farLodSlots = new FarLodPatchSlot[FarLodMaxLeafSlots];
    private bool _farLodInitialized;
    private int _farLodFrameCounter;
    private int _farLodBuildsThisFrame;
    private int _farLodMaxLevel = 5;

    private readonly GVector3[] _farLodVerts = new GVector3[FarLodTotalVertCount];
    private readonly GVector3[] _farLodNorms = new GVector3[FarLodTotalVertCount];
    private readonly GColor[] _farLodCols = new GColor[FarLodTotalVertCount];
    private readonly GVector2[] _farLodUvs = new GVector2[FarLodTotalVertCount];
    private readonly GVector2[] _farLodUv2s = new GVector2[FarLodTotalVertCount];
    private readonly int[] _farLodIndices = BuildFarLodPatchIndices();
    private readonly global::Godot.Collections.Array _farLodMeshArrays = CreateRadialMeshArrayBuffer();

    private static int[] BuildFarLodPatchIndices()
    {
        const int interiorQuads = (FarLodGridSize - 1) * (FarLodGridSize - 1);
        const int skirtQuads = (FarLodGridSize - 1) * 4;
        var indices = new int[(interiorQuads + skirtQuads) * 6];
        int w = 0;

        for (int iy = 0; iy < FarLodGridSize - 1; iy++)
        {
            for (int ix = 0; ix < FarLodGridSize - 1; ix++)
            {
                int i00 = (iy * FarLodGridSize) + ix;
                int i10 = i00 + 1;
                int i01 = ((iy + 1) * FarLodGridSize) + ix;
                int i11 = i01 + 1;
                indices[w++] = i00; indices[w++] = i01; indices[w++] = i11;
                indices[w++] = i00; indices[w++] = i11; indices[w++] = i10;
            }
        }

        int skBot = FarLodGridVertCount;
        int skTop = FarLodGridVertCount + FarLodGridSize;
        int skLeft = FarLodGridVertCount + (FarLodGridSize * 2);
        int skRight = FarLodGridVertCount + (FarLodGridSize * 3);

        for (int i = 0; i < FarLodGridSize - 1; i++)
        {
            int a = i, b = i + 1, s0 = skBot + i, s1 = s0 + 1;
            indices[w++] = a; indices[w++] = s1; indices[w++] = b;
            indices[w++] = a; indices[w++] = s0; indices[w++] = s1;

            int ta = ((FarLodGridSize - 1) * FarLodGridSize) + i, tb = ta + 1, ts0 = skTop + i, ts1 = ts0 + 1;
            indices[w++] = ta; indices[w++] = tb; indices[w++] = ts1;
            indices[w++] = ta; indices[w++] = ts1; indices[w++] = ts0;

            int la = i * FarLodGridSize, lb = (i + 1) * FarLodGridSize, ls0 = skLeft + i, ls1 = ls0 + 1;
            indices[w++] = la; indices[w++] = ls1; indices[w++] = lb;
            indices[w++] = la; indices[w++] = ls0; indices[w++] = ls1;

            int ra = (i * FarLodGridSize) + (FarLodGridSize - 1), rb = ((i + 1) * FarLodGridSize) + (FarLodGridSize - 1);
            int rs0 = skRight + i, rs1 = rs0 + 1;
            indices[w++] = ra; indices[w++] = rb; indices[w++] = rs1;
            indices[w++] = ra; indices[w++] = rs1; indices[w++] = rs0;
        }
        return indices;
    }

    private void EnsureRadialFarLodInitializedUnsafe()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || _radialFarShellMaterial == null) return;
        if (_farLodInitialized && _farLodSlots[0] != null && IsInstanceValid(_farLodSlots[0].Instance)) return;

        _farLodMaxLevel = _radialHollowConfig.InnerRadius >= 1500.0f ? 6 : 4;
        _farLodNodeCount = 0;
        for (int f = 0; f < 6; f++)
        {
            InitFarLodNode(_farLodNodeCount++, f, 0, -1.0f, 1.0f, -1.0f, 1.0f);
        }

        for (int i = 0; i < FarLodMaxLeafSlots; i++)
        {
            if (_farLodSlots[i]?.Instance != null && IsInstanceValid(_farLodSlots[i].Instance))
            {
                _farLodSlots[i].Instance.Visible = false;
                _farLodSlots[i].NodeIndex = -1;
                continue;
            }
            var inst = new MeshInstance3D
            {
                Name = $"RadialFarLodPatch_{i}",
                Visible = false,
                MaterialOverride = _radialFarShellMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _radialHollowRoot.AddChild(inst);
            Rid rid = RenderingServer.MeshCreate();
            RenderingServer.InstanceSetBase(inst.GetInstance(), rid);
            _farLodSlots[i] = new FarLodPatchSlot { Instance = inst, MeshRid = rid, NodeIndex = -1, LastFrameSeen = -1 };
        }

        _farLodFrameCounter = 0;
        _farLodInitialized = true;
    }

    private void InitFarLodNode(int idx, int face, int level, float u0, float u1, float v0, float v1)
    {
        SVector3 fn = s_farLodFaceNormals[face];
        SVector3 fu = s_farLodFaceU[face];
        SVector3 fv = s_farLodFaceV[face];
        float uc = 0.5f * (u0 + u1), vc = 0.5f * (v0 + v1);
        SVector3 dir = SVector3.Normalize(fn + (fu * uc) + (fv * vc));
        float rCenter = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, dir);
        SVector3 centerPos = _radialHollowConfig.SphereCenter + (dir * rCenter);

        SVector3 c00 = _radialHollowConfig.SphereCenter + (SVector3.Normalize(fn + (fu * u0) + (fv * v0)) * rCenter);
        SVector3 c11 = _radialHollowConfig.SphereCenter + (SVector3.Normalize(fn + (fu * u1) + (fv * v1)) * rCenter);
        float halfSpan = 0.5f * SVector3.Distance(c00, c11);
        float reliefPad = MathF.Max(16.0f, _radialHollowConfig.ReliefAmplitude * 0.65f);

        _farLodNodes[idx] = new FarLodNode
        {
            Face = face,
            Level = level,
            UMin = u0, UMax = u1, VMin = v0, VMax = v1,
            FirstChild = -1,
            Center = centerPos,
            CenterNormal = -dir,
            BoundingRadius = halfSpan + reliefPad,
            SlotIndex = -1
        };
    }

    private void UpdateRadialFarLodAndOcclusion(SVector3 playerPos)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;
        EnsureRadialFarLodInitializedUnsafe();
        if (!_farLodInitialized) return;

        Camera3D? cam = _cameraController?.Camera ?? GetViewport()?.GetCamera3D();
        if (cam == null) return;

        _farLodFrameCounter++;
        _farLodBuildsThisFrame = 0;
        int buildLimit = _farLodFrameCounter <= 3 ? FarLodWarmupBuildsPerFrame : FarLodMaxBuildsPerFrame;

        Span<Plane> frustum = stackalloc Plane[5];
        ExtractZeroAllocFrustumPlanes(cam, frustum);
        GVector3 gCamPos = cam.GlobalPosition;
        SVector3 camPos = new(gCamPos.X, gCamPos.Y, gCamPos.Z);

        for (int f = 0; f < 6; f++)
        {
            TraverseFarLodNode(f, camPos, playerPos, frustum, buildLimit);
        }

        for (int i = 0; i < FarLodMaxLeafSlots; i++)
        {
            FarLodPatchSlot slot = _farLodSlots[i];
            if (slot != null && slot.Instance != null && IsInstanceValid(slot.Instance))
            {
                slot.Instance.Visible = slot.LastFrameSeen == _farLodFrameCounter && slot.NodeIndex >= 0;
            }
        }

        UpdateRadialChunkOcclusionCulling(camPos, playerPos, frustum);
    }

    private bool TraverseFarLodNode(int nodeIdx, SVector3 camPos, SVector3 playerPos, ReadOnlySpan<Plane> frustum, int buildLimit)
    {
        ref FarLodNode node = ref _farLodNodes[nodeIdx];
        GVector3 gCenter = new(node.Center.X, node.Center.Y, node.Center.Z);
        for (int p = 0; p < 5; p++)
        {
            if (frustum[p].DistanceTo(gCenter) < -node.BoundingRadius) return false;
        }

        float distToPlayer = SVector3.Distance(playerPos, node.Center);
        if (distToPlayer + node.BoundingRadius < RadialFarShellHoleRadiusMeters - 8.0f) return false;

        float distToCam = SVector3.Distance(camPos, node.Center);
        bool wantsSplit = node.Level < _farLodMaxLevel && (node.BoundingRadius / MathF.Max(20.0f, distToCam)) > 0.36f;

        if (wantsSplit)
        {
            if (node.FirstChild < 0 && _farLodNodeCount + 4 <= FarLodMaxNodes)
            {
                int fc = _farLodNodeCount;
                _farLodNodeCount += 4;
                float um = 0.5f * (node.UMin + node.UMax);
                float vm = 0.5f * (node.VMin + node.VMax);
                int f = node.Face, lvl = node.Level + 1;
                InitFarLodNode(fc + 0, f, lvl, node.UMin, um, node.VMin, vm);
                InitFarLodNode(fc + 1, f, lvl, um, node.UMax, node.VMin, vm);
                InitFarLodNode(fc + 2, f, lvl, node.UMin, um, vm, node.VMax);
                InitFarLodNode(fc + 3, f, lvl, um, node.UMax, vm, node.VMax);
                _farLodNodes[nodeIdx].FirstChild = fc;
            }

            int childStart = _farLodNodes[nodeIdx].FirstChild;
            if (childStart >= 0)
            {
                bool allCovered = true;
                for (int c = 0; c < 4; c++)
                {
                    if (!TraverseFarLodNode(childStart + c, camPos, playerPos, frustum, buildLimit))
                    {
                        allCovered = false;
                    }
                }
                if (allCovered) return true;
            }
        }

        int slotIdx = _farLodNodes[nodeIdx].SlotIndex;
        if (slotIdx < 0 || _farLodSlots[slotIdx].NodeIndex != nodeIdx)
        {
            if (_farLodBuildsThisFrame >= buildLimit)
            {
                return false;
            }
            slotIdx = AllocateFarLodSlot(nodeIdx);
            if (slotIdx < 0) return false;
            BuildAndUploadFarLodPatch(nodeIdx, slotIdx);
            _farLodBuildsThisFrame++;
        }

        _farLodSlots[slotIdx].LastFrameSeen = _farLodFrameCounter;
        return true;
    }

    private int AllocateFarLodSlot(int nodeIdx)
    {
        int oldestIdx = -1;
        int oldestFrame = int.MaxValue;
        for (int i = 0; i < FarLodMaxLeafSlots; i++)
        {
            FarLodPatchSlot slot = _farLodSlots[i];
            if (slot.NodeIndex < 0) { oldestIdx = i; break; }
            if (slot.LastFrameSeen < oldestFrame) { oldestFrame = slot.LastFrameSeen; oldestIdx = i; }
        }
        if (oldestIdx < 0) return -1;

        int prevNode = _farLodSlots[oldestIdx].NodeIndex;
        if (prevNode >= 0 && prevNode < _farLodNodeCount)
        {
            _farLodNodes[prevNode].SlotIndex = -1;
        }
        _farLodSlots[oldestIdx].NodeIndex = nodeIdx;
        _farLodNodes[nodeIdx].SlotIndex = oldestIdx;
        return oldestIdx;
    }

    private void BuildAndUploadFarLodPatch(int nodeIdx, int slotIdx)
    {
        ref readonly FarLodNode node = ref _farLodNodes[nodeIdx];
        SVector3 fn = s_farLodFaceNormals[node.Face];
        SVector3 fu = s_farLodFaceU[node.Face];
        SVector3 fv = s_farLodFaceV[node.Face];
        SVector3 center = _radialHollowConfig.SphereCenter;
        float waterTableR = _radialHollowConfig.InnerRadius + 0.35f;
        float rockStartH = MathF.Max(26.0f, _radialHollowConfig.ReliefAmplitude * 0.55f);
        float snowStartH = MathF.Max(48.0f, _radialHollowConfig.ReliefAmplitude * 0.88f);
        float uSpan = node.UMax - node.UMin;
        float eps = Math.Clamp(uSpan * 0.04f, 0.0012f, 0.025f);
        float patchBias = Math.Clamp((1.0f / (1 << node.Level)) * 4.2f, 0.35f, 5.5f);
        float skirtDepth = Math.Clamp(node.BoundingRadius * 0.14f, 5.0f, 65.0f);

        for (int iy = 0; iy < FarLodGridSize; iy++)
        {
            float tv = node.VMin + ((node.VMax - node.VMin) * iy / (FarLodGridSize - 1));
            for (int ix = 0; ix < FarLodGridSize; ix++)
            {
                float tu = node.UMin + (uSpan * ix / (FarLodGridSize - 1));
                SVector3 dir = SVector3.Normalize(fn + (fu * tu) + (fv * tv));
                float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, dir);
                float shellR = localR + patchBias;
                SVector3 worldPos = center + (dir * shellR);

                SVector3 epsU = SVector3.Normalize(dir + (fu * eps));
                SVector3 epsV = SVector3.Normalize(dir + (fv * eps));
                SVector3 p0 = dir * localR;
                SVector3 pU = epsU * HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, epsU);
                SVector3 pV = epsV * HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, epsV);
                SVector3 geomN = SVector3.Cross(pU - p0, pV - p0);
                if (SVector3.Dot(geomN, -dir) < 0.0f) geomN = -geomN;
                SVector3 nInward = geomN.LengthSquared() > 1e-8f ? SVector3.Normalize(geomN) : -dir;

                float inwardH = _radialHollowConfig.InnerRadius - localR;
                float slope = 1.0f - Math.Clamp(SVector3.Dot(nInward, -dir), 0.0f, 1.0f);
                HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in _radialHollowConfig, dir, out _, out float moist, out _);
                bool isWater = localR > waterTableR;
                SVector3 rgb = EvaluateFarLodSurfaceColor(biome, localR, waterTableR, inwardH, rockStartH, snowStartH, moist, slope);

                int idx = (iy * FarLodGridSize) + ix;
                float isWater01 = isWater ? 1.0f : 0.0f;
                float heightAboveSea = waterTableR - localR;
                _farLodVerts[idx] = new GVector3(worldPos.X, worldPos.Y, worldPos.Z);
                _farLodNorms[idx] = new GVector3(nInward.X, nInward.Y, nInward.Z);
                _farLodCols[idx] = new GColor(rgb.X, rgb.Y, rgb.Z, isWater01);
                _farLodUvs[idx] = new GVector2(heightAboveSea, moist);
                _farLodUv2s[idx] = new GVector2(isWater01, slope);
            }
        }

        int skBot = FarLodGridVertCount, skTop = skBot + FarLodGridSize, skLeft = skTop + FarLodGridSize, skRight = skLeft + FarLodGridSize;
        for (int i = 0; i < FarLodGridSize; i++)
        {
            CopySkirtVertex(i, skBot + i, center, skirtDepth);
            CopySkirtVertex(((FarLodGridSize - 1) * FarLodGridSize) + i, skTop + i, center, skirtDepth);
            CopySkirtVertex(i * FarLodGridSize, skLeft + i, center, skirtDepth);
            CopySkirtVertex((i * FarLodGridSize) + (FarLodGridSize - 1), skRight + i, center, skirtDepth);
        }

        Rid rid = _farLodSlots[slotIdx].MeshRid;
        RenderingServer.MeshClear(rid);
        _farLodMeshArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(_farLodVerts.AsSpan());
        _farLodMeshArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(_farLodNorms.AsSpan());
        _farLodMeshArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(_farLodCols.AsSpan());
        _farLodMeshArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(_farLodUvs.AsSpan());
        _farLodMeshArrays[(int)Mesh.ArrayType.TexUV2] = Variant.CreateFrom(_farLodUv2s.AsSpan());
        _farLodMeshArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(_farLodIndices.AsSpan());
        RenderingServer.MeshAddSurfaceFromArrays(rid, RenderingServer.PrimitiveType.Triangles, _farLodMeshArrays);
        ClearProvingArraySlots(_farLodMeshArrays);
        _farLodSlots[slotIdx].Instance.MaterialOverride = _radialFarShellMaterial;
    }

    private void CopySkirtVertex(int srcIdx, int dstIdx, SVector3 center, float skirtDepth)
    {
        GVector3 p = _farLodVerts[srcIdx];
        GVector3 outDir = new GVector3(p.X - center.X, p.Y - center.Y, p.Z - center.Z).Normalized();
        _farLodVerts[dstIdx] = p + (outDir * skirtDepth);
        _farLodNorms[dstIdx] = _farLodNorms[srcIdx];
        _farLodCols[dstIdx] = _farLodCols[srcIdx];
        _farLodUvs[dstIdx] = _farLodUvs[srcIdx];
        _farLodUv2s[dstIdx] = _farLodUv2s[srcIdx];
    }

    private static SVector3 EvaluateFarLodSurfaceColor(
        HollowBiomeKind biome, float localR, float waterTableR, float inwardH, float rockStartH, float snowStartH, float moist, float slope)
    {
        if (localR > waterTableR)
        {
            float subDepth = localR - waterTableR;
            return subDepth < 0.85f
                ? SVector3.Lerp(new SVector3(0.62f, 0.86f, 0.88f), new SVector3(0.10f, 0.44f, 0.52f), Math.Clamp(subDepth / 0.85f, 0f, 1f))
                : SVector3.Lerp(new SVector3(0.10f, 0.44f, 0.52f), new SVector3(0.03f, 0.14f, 0.28f), Math.Clamp((subDepth - 0.85f) / 10f, 0f, 1f));
        }

        SVector3 rgb = biome switch
        {
            HollowBiomeKind.EmeraldJungle => SVector3.Lerp(new SVector3(0.11f, 0.34f, 0.14f), new SVector3(0.22f, 0.48f, 0.18f), moist),
            HollowBiomeKind.RedwoodHighlands => SVector3.Lerp(new SVector3(0.16f, 0.28f, 0.13f), new SVector3(0.28f, 0.24f, 0.15f), slope),
            HollowBiomeKind.SunlitMesa => SVector3.Lerp(new SVector3(0.84f, 0.42f, 0.18f), new SVector3(0.68f, 0.24f, 0.10f), slope),
            HollowBiomeKind.VolcanicBasalt => SVector3.Lerp(new SVector3(0.06f, 0.06f, 0.08f), new SVector3(0.16f, 0.10f, 0.10f), Math.Clamp(inwardH / 90f, 0f, 1f)),
            HollowBiomeKind.AmethystCrystalGrove => SVector3.Lerp(new SVector3(0.24f, 0.12f, 0.42f), new SVector3(0.48f, 0.20f, 0.68f), moist),
            _ => new SVector3(0.28f, 0.30f, 0.34f)
        };

        float aboveWater = waterTableR - localR;
        if (aboveWater < 1.85f && slope < 0.65f)
        {
            float bankT = 1.0f - Math.Clamp(aboveWater / 1.85f, 0f, 1f);
            SVector3 wetBank = biome == HollowBiomeKind.VolcanicBasalt
                ? new SVector3(0.08f, 0.08f, 0.10f)
                : (biome == HollowBiomeKind.SunlitMesa ? new SVector3(0.46f, 0.18f, 0.08f) : new SVector3(0.26f, 0.24f, 0.18f));
            rgb = SVector3.Lerp(rgb, wetBank, bankT * 0.72f);
        }
        if (inwardH > rockStartH && biome != HollowBiomeKind.VolcanicBasalt)
        {
            float rockT = Math.Clamp((inwardH - rockStartH) / 24.0f, 0f, 1f);
            SVector3 rockTarget = biome == HollowBiomeKind.SunlitMesa ? new SVector3(0.46f, 0.24f, 0.13f) : new SVector3(0.26f, 0.28f, 0.31f);
            rgb = SVector3.Lerp(rgb, rockTarget, rockT);
        }
        if (inwardH > snowStartH && biome == HollowBiomeKind.AlpinePeaks && slope < 0.55f)
        {
            rgb = SVector3.Lerp(rgb, new SVector3(0.84f, 0.89f, 0.95f), Math.Clamp((inwardH - snowStartH) / 24.0f, 0f, 1f));
        }
        if (slope > 0.38f && (inwardH <= snowStartH || biome != HollowBiomeKind.AlpinePeaks))
        {
            SVector3 steepTarget = biome == HollowBiomeKind.SunlitMesa ? new SVector3(0.46f, 0.24f, 0.13f) : new SVector3(0.22f, 0.21f, 0.20f);
            rgb = SVector3.Lerp(rgb, steepTarget, Math.Clamp((slope - 0.38f) * 1.6f, 0f, 0.85f));
        }
        return rgb;
    }

    private void ExtractZeroAllocFrustumPlanes(Camera3D cam, Span<Plane> planes)
    {
        Transform3D xf = cam.GlobalTransform;
        GVector3 pos = xf.Origin;
        GVector3 fwd = -xf.Basis.Z.Normalized();
        GVector3 right = xf.Basis.X.Normalized();
        GVector3 up = xf.Basis.Y.Normalized();
        GVector2 vpSize = GetViewport().GetVisibleRect().Size;
        float aspect = vpSize.Y > 1.0f ? vpSize.X / vpSize.Y : 1.7777f;
        float halfVRad = Mathf.DegToRad(cam.Fov * 0.5f) + 0.06f;
        float halfHRad = MathF.Atan(MathF.Tan(halfVRad) * aspect) + 0.06f;
        float cosV = MathF.Cos(halfVRad), sinV = MathF.Sin(halfVRad);
        float cosH = MathF.Cos(halfHRad), sinH = MathF.Sin(halfHRad);

        planes[0] = new Plane(fwd, pos + fwd * cam.Near);
        planes[1] = new Plane((fwd * sinH + right * cosH).Normalized(), pos);
        planes[2] = new Plane((fwd * sinH - right * cosH).Normalized(), pos);
        planes[3] = new Plane((fwd * sinV + up * cosV).Normalized(), pos);
        planes[4] = new Plane((fwd * sinV - up * cosV).Normalized(), pos);
    }

    private bool ShouldRadialChunkBeVisible(ChunkCoord coord, SVector3 camPos, SVector3 playerPos, ReadOnlySpan<Plane> frustum, bool cameraAboveSurface)
    {
        float cx = (coord.X * VoxelChunk.SizeX) + 8.0f;
        float cy = (coord.Y * VoxelChunk.SizeY) + 8.0f;
        float cz = (coord.Z * VoxelChunk.SizeZ) + 8.0f;
        GVector3 gChunkCenter = new(cx, cy, cz);
        const float chunkRadius = 15.0f;
        for (int p = 0; p < 5; p++)
        {
            if (frustum[p].DistanceTo(gChunkCenter) < -chunkRadius) return false;
        }
        if (cameraAboveSurface)
        {
            SVector3 chunkPos = new(cx, cy, cz);
            if (SVector3.DistanceSquared(chunkPos, playerPos) > 34.0f * 34.0f)
            {
                SVector3 offset = chunkPos - _radialHollowConfig.SphereCenter;
                float r = offset.Length();
                if (r > 1e-4f)
                {
                    float surfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, offset / r);
                    if ((surfR - r) < -22.0f) return false;
                }
            }
        }
        return true;
    }

    private void UpdateRadialChunkOcclusionCulling(SVector3 camPos, SVector3 playerPos, ReadOnlySpan<Plane> frustum)
    {
        SVector3 camOff = camPos - _radialHollowConfig.SphereCenter;
        float camR = camOff.Length();
        bool camAboveSurface = camR > 1e-4f &&
            (HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, camOff / camR) - camR) > 2.0f;
        foreach (var kvp in _radialChunkRids)
        {
            if (IsInstanceValid(kvp.Value.Instance))
            {
                kvp.Value.Instance.Visible = ShouldRadialChunkBeVisible(kvp.Key, camPos, playerPos, frustum, camAboveSurface);
            }
        }
    }

    private void ApplyUploadedChunkOcclusionVisibility(ChunkCoord coord, MeshInstance3D inst)
    {
        Camera3D? cam = _cameraController?.Camera ?? GetViewport()?.GetCamera3D();
        if (cam == null)
        {
            inst.Visible = true;
            return;
        }
        Span<Plane> frustum = stackalloc Plane[5];
        ExtractZeroAllocFrustumPlanes(cam, frustum);
        GVector3 gCamPos = cam.GlobalPosition;
        SVector3 camPos = new(gCamPos.X, gCamPos.Y, gCamPos.Z);
        SVector3 camOff = camPos - _radialHollowConfig.SphereCenter;
        float camR = camOff.Length();
        bool camAbove = camR > 1e-4f && (HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, camOff / camR) - camR) > 2.0f;
        inst.Visible = ShouldRadialChunkBeVisible(coord, camPos, _radialHollowSnapshot.PlayerBody.Position, frustum, camAbove);
    }

    private void FindNearestPlanetoidRetentionBounds(SVector3 centerPos, out SVector3 planetoidCenter, out float planetoidRetentionRadius)
    {
        planetoidCenter = default;
        planetoidRetentionRadius = 0.0f;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < _radialPlanetoidField.Count; i++)
        {
            FloatingPlanetoidEntry entry = _radialPlanetoidField.GetEntry(i);
            float maxKeep = entry.EffectiveOuterRadius + 160.0f;
            float dSq = SVector3.DistanceSquared(centerPos, entry.Center);
            if (dSq <= maxKeep * maxKeep && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                planetoidCenter = entry.Center;
                planetoidRetentionRadius = entry.EffectiveOuterRadius + 32.0f;
            }
        }
    }
}
