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

    private const string RadialWaterDepthAndAaGlsl = """
        uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
        float eval_scene_depth_diff(vec2 screen_uv, vec3 view_pos, mat4 inv_proj, float fallback_depth) {
            float raw_depth = texture(depth_tex, screen_uv).x;
            if (raw_depth <= 0.00001) return fallback_depth;
            vec4 sp = inv_proj * vec4(screen_uv * 2.0 - 1.0, raw_depth, 1.0);
            if (abs(sp.w) < 1e-6) return fallback_depth;
            float scene_z = -(sp.z / sp.w);
            return max(0.0, scene_z - (-view_pos.z));
        }
        vec2 eval_dual_wave_shore_foam(float shore_dist, float n_a, float n_b, float detail_n, float t, float freq_scale, float max_reach) {
            float warp = (n_a - 0.5) * 0.45 + (n_b - 0.5) * 0.25;
            float sd = max(0.0, shore_dist + warp * 0.45);
            float w1 = sin(sd * (6.5 * freq_scale) - t * 2.1 + n_a * 3.2);
            float w2 = sin(sd * (11.5 * freq_scale) + t * 1.45 - n_b * 4.0);
            float c1 = smoothstep(0.54, 0.94, w1) * (1.0 - smoothstep(0.10 * max_reach, max_reach, sd));
            float c2 = smoothstep(0.58, 0.96, w2) * (1.0 - smoothstep(0.05 * max_reach, 0.68 * max_reach, sd));
            float contact = (1.0 - smoothstep(0.0, 0.24 * max_reach, shore_dist)) * (0.55 + 0.45 * n_a);
            float foam = clamp(max(contact, max(c1 * 0.92, c2 * 0.72)) * (0.58 + 0.42 * detail_n), 0.0, 1.0);
            float wet_shore = 1.0 - smoothstep(0.0, 0.35 * max_reach, shore_dist);
            return vec2(foam, wet_shore);
        }
        """;

    private static ShaderMaterial CreateRadialFarShellShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 c = config.SphereCenter;
        var farShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                uniform vec3 u_sphere_center = vec3(0.0);
                uniform vec3 u_player_pos = vec3(0.0);
                uniform float u_inner_hole_radius = 104.0;
                uniform float u_inner_radius = 5000.0;
                uniform vec3 u_biome_tint = vec3(0.14, 0.38, 0.16);
                uniform float u_biome_tint_strength = 0.0;
                varying vec3 v_world_pos;
                varying vec3 v_local_pos;
                varying vec3 v_world_normal;
                varying vec2 v_uv;
                varying vec2 v_uv2;
                float fh3(vec3 p) { p = fract(p * vec3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return fract((p.x + p.y) * p.z); }
                float fn3(vec3 p) {
                    vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
                    return mix(mix(mix(fh3(i), fh3(i + vec3(1,0,0)), f.x), mix(fh3(i + vec3(0,1,0)), fh3(i + vec3(1,1,0)), f.x), f.y),
                               mix(mix(fh3(i + vec3(0,0,1)), fh3(i + vec3(1,0,1)), f.x), mix(fh3(i + vec3(0,1,1)), fh3(i + vec3(1,1,1)), f.x), f.y), f.z);
                }
                vec4 fn3_grad(vec3 p) {
                    vec3 i = floor(p);
                    vec3 f = fract(p);
                    vec3 u = f * f * (3.0 - 2.0 * f);
                    vec3 du = 6.0 * f * (1.0 - f);
                    float a = fh3(i);
                    float b = fh3(i + vec3(1.0, 0.0, 0.0));
                    float c = fh3(i + vec3(0.0, 1.0, 0.0));
                    float d = fh3(i + vec3(1.0, 1.0, 0.0));
                    float e = fh3(i + vec3(0.0, 0.0, 1.0));
                    float g = fh3(i + vec3(1.0, 0.0, 1.0));
                    float h = fh3(i + vec3(0.0, 1.0, 1.0));
                    float k = fh3(i + vec3(1.0, 1.0, 1.0));
                    float k1 = b - a;
                    float k2 = c - a;
                    float k3 = e - a;
                    float k4 = a - b - c + d;
                    float k5 = a - c - e + h;
                    float k6 = a - b - e + g;
                    float k7 = -a + b + c - d + e - g - h + k;
                    float val = a + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z;
                    vec3 grad = du * vec3(
                        k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z,
                        k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x,
                        k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y
                    );
                    return vec4(val, grad);
                }
                void vertex() {
                    v_local_pos = VERTEX; v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    v_uv = UV;
                    v_uv2 = UV2;
                }
                void fragment() {
                    float view_dist = distance(v_world_pos, u_player_pos);
                    if (view_dist < u_inner_hole_radius) discard;

                    vec3 radial_up = normalize(u_sphere_center - v_world_pos);
                    vec3 w_n = normalize(v_world_normal);
                    float is_water = max(step(0.5, COLOR.a), step(0.5, v_uv2.x));

                    vec3 up_ref = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                    vec3 t1 = normalize(cross(up_ref, radial_up));
                    vec3 t2 = cross(radial_up, t1);

                    float macro_scale = u_inner_radius >= 1500.0 ? 0.0024 : 0.0085;
                    float detail_scale = u_inner_radius >= 1500.0 ? 0.015 : 0.042;
                    vec3 p_macro = v_world_pos * macro_scale;
                    float m0 = fn3(p_macro);
                    float mx = fn3(p_macro + t1 * 0.35);
                    float mz = fn3(p_macro + t2 * 0.35);

                    vec3 p_detail = v_world_pos * detail_scale + radial_up * (m0 * 1.8);
                    float d0 = fn3(p_detail);
                    float dx = fn3(p_detail + t1 * 0.35);
                    float dz = fn3(p_detail + t2 * 0.35);

                    float fbm2 = m0 * 0.64 + d0 * 0.36;
                    vec4 r1 = fn3_grad(v_world_pos * 0.018);
                    vec4 r2 = fn3_grad(v_world_pos * 0.075);
                    float far_pixel_footprint = max(length(fwidth(v_world_pos)), 0.01);
                    float far_aa_micro = 1.0 - smoothstep(0.95, 2.80, far_pixel_footprint);
                    float far_aa_fine = 1.0 - smoothstep(0.28, 0.85, far_pixel_footprint);
                    float micro_lod = (1.0 - smoothstep(140.0, 950.0, view_dist)) * far_aa_micro;
                    float fine_lod = (1.0 - smoothstep(65.0, 340.0, view_dist)) * far_aa_fine;
                    vec4 r3 = micro_lod > 0.005 ? fn3_grad(v_world_pos * 0.32) : vec4(0.5, 0.0, 0.0, 0.0);
                    vec4 r4 = fine_lod > 0.005 ? fn3_grad(v_world_pos * 1.15) : vec4(0.5, 0.0, 0.0, 0.0);
                    float rock_f1 = r1.x;
                    float rock_f2 = r2.x;
                    float rock_f3 = r3.x;
                    float rock_f4 = r4.x;
                    vec3 grad_f1 = r1.yzw * 0.018;
                    vec3 grad_f2 = r2.yzw * 0.075;
                    vec3 grad_f3 = r3.yzw * (0.32 * micro_lod);
                    vec3 grad_f4 = r4.yzw * (1.15 * fine_lod);
                    float height_above_sea = v_uv.x;
                    float strata_phase = height_above_sea * 0.28 + rock_f1 * 4.2 + rock_f2 * 1.4 + rock_f3 * 0.45;
                    float strata_band = 0.5 + 0.5 * sin(strata_phase);
                    float strata_deriv = 0.5 * cos(strata_phase);
                    vec3 grad_strata = strata_deriv * (0.28 * radial_up + 4.2 * grad_f1 + 1.4 * grad_f2 + 0.45 * grad_f3);
                    float ridge_crag = 1.0 - abs(rock_f2 * 2.0 - 1.0);
                    float canopy_tuft = mix(0.78, 1.14, rock_f3 * 0.60 + rock_f4 * 0.40);
                    float rock_mod = mix(0.72, 1.10, rock_f1 * 0.36 + rock_f2 * 0.28 + strata_band * 0.20 + ridge_crag * 0.16) * canopy_tuft;

                    float frac_sign = (rock_f2 - 0.5) / sqrt((rock_f2 - 0.5) * (rock_f2 - 0.5) + 0.015);
                    vec3 rock_grad = grad_f1 * 12.0 + grad_f2 * 5.2 + grad_f3 * 1.65 + grad_f4 * 0.45 + grad_strata * 2.6 + (frac_sign * grad_f2 * 3.2);
                    vec3 rock_pert_world = (rock_grad - w_n * dot(w_n, rock_grad)) * (1.0 - is_water);
                    vec3 macro_pert_world = (t1 * ((m0 - mx) * 1.25 + (d0 - dx) * 0.60) + t2 * ((m0 - mz) * 1.25 + (d0 - dz) * 0.60)) * (1.0 - is_water * 0.88);
                    vec3 pert_world = macro_pert_world - rock_pert_world;
                    float pert_len = length(pert_world);
                    if (pert_len > 0.92) pert_world *= (0.92 / pert_len);
                    vec3 n_world_pert = normalize(w_n + pert_world);
                    NORMAL = normalize((VIEW_MATRIX * vec4(n_world_pert, 0.0)).xyz);

                    vec3 c_raw = COLOR.rgb;
                    float shore_slope = v_uv2.y;
                    float is_far_white_color = smoothstep(0.76, 0.88, c_raw.r) * smoothstep(0.73, 0.85, c_raw.g) * smoothstep(0.02, 0.055, c_raw.r - c_raw.b);
                    float far_shore_band = (1.0 - is_water) * smoothstep(-0.15, 0.25, height_above_sea) * (1.0 - smoothstep(2.6, 4.2, height_above_sea)) * (1.0 - smoothstep(0.24, 0.42, shore_slope));
                    float far_white_sand_w = clamp(max(is_far_white_color * (1.0 - is_water), far_shore_band), 0.0, 1.0);

                    vec3 far_wind_dir = normalize(t1 * 0.82 + t2 * 0.57);
                    vec3 far_cross_dir = cross(radial_up, far_wind_dir);
                    float far_rip_phase = dot(v_world_pos, far_wind_dir) * 1.45 + rock_f1 * 3.8 + rock_f2 * 1.2 + dot(v_world_pos, far_cross_dir) * 0.25;
                    float far_rip_wave = sin(far_rip_phase) + 0.30 * sin(2.0 * far_rip_phase - 0.55);
                    if (far_white_sand_w > 0.01) {
                        vec3 far_rip_grad = (cos(far_rip_phase) + 0.60 * cos(2.0 * far_rip_phase - 0.55))
                                          * (1.45 * far_wind_dir + 0.25 * far_cross_dir + grad_f1 * 3.8 + grad_f2 * 1.2)
                                          * (0.28 + 0.72 * micro_lod);
                        vec3 far_sand_micro = grad_f3 * 0.45 + grad_f4 * 0.35;
                        vec3 sand_pert_world = ((far_rip_grad - w_n * dot(w_n, far_rip_grad)) * 0.32)
                                             + ((far_sand_micro - w_n * dot(w_n, far_sand_micro)) * 0.35);
                        pert_world = mix(pert_world, sand_pert_world, far_white_sand_w);
                        n_world_pert = normalize(w_n + pert_world);
                        NORMAL = normalize((VIEW_MATRIX * vec4(n_world_pert, 0.0)).xyz);
                    }

                    vec3 c_dir = normalize(v_world_pos - u_sphere_center);
                    float cs1 = sin(c_dir.x * 11.0 + c_dir.z * 7.0 + TIME * 0.015) * cos(c_dir.y * 9.0 - c_dir.x * 5.0 - TIME * 0.010);
                    float cs2 = sin(c_dir.z * 19.0 - c_dir.y * 13.0 + TIME * 0.022) * cos(c_dir.x * 17.0 + c_dir.y * 11.0);
                    float cloud_shadow = mix(0.64, 1.0, smoothstep(-0.35, 0.45, cs1 * 0.65 + cs2 * 0.35));

                    float c_max = max(c_raw.r, max(c_raw.g, c_raw.b));
                    float far_amethyst_w = (1.0 - is_water) * smoothstep(1.08, 1.35, c_raw.b / max(c_raw.r, 0.02)) * smoothstep(1.35, 1.95, c_raw.b / max(c_raw.g, 0.02));
                    float far_mesa_w = (1.0 - is_water) * smoothstep(0.32, 0.54, c_raw.r) * smoothstep(1.20, 1.65, c_raw.r / max(c_raw.g, 0.02)) * smoothstep(1.30, 1.95, c_raw.g / max(c_raw.b, 0.02));
                    float is_mesa_tint = smoothstep(0.30, 0.50, u_biome_tint.r) * smoothstep(1.35, 2.10, u_biome_tint.r / max(u_biome_tint.g, 0.02));
                    float near_biome_w = (1.0 - is_water) * (1.0 - smoothstep(140.0, 520.0, view_dist));
                    far_mesa_w = clamp(max(far_mesa_w, is_mesa_tint * near_biome_w * clamp(u_biome_tint_strength * 2.5, 0.0, 1.0)), 0.0, 1.0);
                    float far_volcanic_w = (1.0 - is_water) * (1.0 - smoothstep(0.18, 0.28, c_max)) * (1.0 - far_amethyst_w) * (1.0 - far_mesa_w);
                    float far_jungle_w = clamp(1.0 - far_mesa_w - far_volcanic_w - far_amethyst_w, 0.0, 1.0);

                    vec3 mesa_canyon_col = mix(vec3(0.44, 0.19, 0.08), vec3(0.72, 0.34, 0.14), strata_band);
                    vec3 far_base_col = mix(c_raw, mesa_canyon_col, far_mesa_w * 0.72);
                    if (is_water < 0.5 && u_biome_tint_strength > 0.01) {
                        far_base_col = mix(far_base_col, u_biome_tint, near_biome_w * u_biome_tint_strength * (1.0 - far_white_sand_w));
                    }
                    float slope_dot = clamp(dot(n_world_pert, radial_up), 0.0, 1.0);
                    float sun_shade = clamp((0.62 + 0.34 * slope_dot + (fbm2 - 0.5) * 0.24 + (rock_f2 - 0.5) * 0.14) * cloud_shadow, 0.24, 0.98);
                    float cliff_strata = mix(1.0, 0.78 + 0.28 * strata_band, (1.0 - slope_dot) * (1.0 - is_water));
                    float water_ripple = clamp(0.90 + 0.10 * sin(v_world_pos.x * 0.03 + v_world_pos.z * 0.03 + m0 * 4.0), 0.76, 0.98);
                    vec3 lit_col = clamp(far_base_col * mix(rock_mod * cliff_strata * sun_shade, water_ripple * mix(0.82, 1.0, cloud_shadow), is_water), 0.0, 1.0);
                    float rock_strata_albedo = clamp(mix(0.78, 1.10, strata_band * 0.6 + rock_f2 * 0.4) * mix(0.88, 1.04, rock_f1), 0.72, 1.10);
                    lit_col = clamp(lit_col * mix(rock_strata_albedo, 1.0, is_water), 0.0, 1.0);
                    float far_sand_wet = 1.0 - smoothstep(0.0, 0.95, max(0.0, height_above_sea));
                    float far_shore_wet = (1.0 - is_water) * smoothstep(-1.1, 0.0, height_above_sea) * (1.0 - smoothstep(0.15, 1.85, height_above_sea)) * (1.0 - smoothstep(0.42, 0.78, shore_slope));
                    lit_col *= mix(1.0, 0.56, far_shore_wet * (1.0 - far_white_sand_w));
                    if (far_white_sand_w > 0.01) {
                        vec3 far_sand_col = vec3(0.95, 0.92, 0.86) * (0.91 + clamp(far_rip_wave * 0.06, -0.06, 0.07) + (rock_f4 - 0.5) * 0.05 * fine_lod);
                        far_sand_col *= mix(1.0, 0.66, far_sand_wet);
                        float far_sand_shade = clamp((0.72 + 0.28 * slope_dot) * cloud_shadow, 0.34, 1.0);
                        lit_col = mix(lit_col, clamp(far_sand_col * far_sand_shade, 0.0, 1.0), far_white_sand_w);
                    }

                    float dist_scale = max(420.0, u_inner_radius);
                    float basin_mist = exp(-max(0.0, height_above_sea) * 0.055) * smoothstep(80.0, dist_scale * 0.32, view_dist) * 0.42;
                    float aerial_fog = (1.0 - exp(-max(0.0, view_dist - 100.0) / (dist_scale * 1.45))) * 0.62;
                    float total_fog = clamp(max(aerial_fog, basin_mist + aerial_fog * 0.30), 0.0, 0.68);

                    vec3 view_dir = normalize(v_world_pos - u_player_pos);
                    vec3 sun_dir_player = normalize(u_sphere_center - u_player_pos);
                    float cos_theta = dot(view_dir, sun_dir_player);
                    float g = 0.62;
                    float hg = (1.0 - g * g) / (4.0 * 3.14159265 * pow(max(0.05, 1.0 + g * g - 2.0 * g * cos_theta), 1.5));
                    float mie = clamp(hg * 0.28, 0.0, 0.35);

                    vec3 jungle_haze = mix(vec3(0.06, 0.28, 0.28), vec3(0.14, 0.40, 0.36), mie * 0.65);
                    vec3 mesa_haze = mix(vec3(0.54, 0.34, 0.19), vec3(0.76, 0.52, 0.28), mie * 0.75);
                    vec3 volcanic_haze = mix(vec3(0.07, 0.07, 0.09), vec3(0.16, 0.12, 0.13), mie * 0.50);
                    vec3 amethyst_haze = mix(vec3(0.12, 0.08, 0.24), vec3(0.24, 0.15, 0.42), mie * 0.60);

                    vec3 biome_aerial_col = (jungle_haze * far_jungle_w)
                                          + (mesa_haze * far_mesa_w)
                                          + (volcanic_haze * far_volcanic_w)
                                          + (amethyst_haze * far_amethyst_w);
                    vec3 humid_basin_col = vec3(0.05, 0.26, 0.27);
                    vec3 valley_haze_col = mix(humid_basin_col, biome_aerial_col, clamp(far_volcanic_w * 0.75 + far_amethyst_w * 0.65 + far_mesa_w * 0.35, 0.0, 1.0));
                    vec3 fog_col = clamp(mix(biome_aerial_col, valley_haze_col, clamp(basin_mist * 1.35, 0.0, 0.85)), 0.0, 1.0);

                    vec3 ridge_tint = mix(biome_aerial_col * 1.35 + vec3(0.08), vec3(0.86, 0.64, 0.36), far_mesa_w);
                    float ridge_glow = clamp(smoothstep(24.0, 72.0, height_above_sea) * smoothstep(0.40, 0.88, slope_dot) * (0.04 + 0.12 * mie) * cloud_shadow, 0.0, 0.14);
                    float matte_rough = mix(0.95, 0.85, rock_f2 * 0.55 + rock_f3 * 0.45);
                    matte_rough = mix(matte_rough, 0.28, far_shore_wet * (1.0 - far_white_sand_w));
                    matte_rough = mix(matte_rough, mix(0.76, 0.24, far_sand_wet), far_white_sand_w);

                    float fwidth_n = length(fwidth(NORMAL));
                    float fwidth_p = length(fwidth(v_world_pos));
                    float dist_fade = clamp(max(smoothstep(90.0, 900.0, view_dist), smoothstep(0.35, 3.8, fwidth_p)), 0.0, 1.0);

                    ALBEDO = clamp(mix(lit_col, fog_col, total_fog), 0.0, 1.0);
                    EMISSION = clamp((fog_col * total_fog * 0.10) + (ridge_tint * ridge_glow), 0.0, 0.28);
                    float far_water_damp = smoothstep(180.0, 1400.0, view_dist);
                    float base_rough = mix(matte_rough, mix(0.18, 0.62, far_water_damp), is_water);
                    ROUGHNESS = max(base_rough, clamp(fwidth_n * 0.6 + dist_fade * 0.35, 0.15, 0.94));
                    METALLIC = 0.0;
                    float base_spec = mix(mix(0.12, mix(0.28, 0.52, far_sand_wet), far_white_sand_w), mix(0.55, 0.18, far_water_damp), is_water);
                    base_spec = mix(base_spec, 0.44, far_shore_wet * (1.0 - far_white_sand_w));
                    SPECULAR = base_spec * mix(1.0, 0.20, dist_fade);
                }
                """
        };
        var mat = new ShaderMaterial { Shader = farShader };
        mat.SetShaderParameter("u_sphere_center", new GVector3(c.X, c.Y, c.Z));
        mat.SetShaderParameter("u_inner_hole_radius", RadialFarShellHoleRadiusMeters);
        mat.SetShaderParameter("u_inner_radius", config.InnerRadius);
        mat.SetShaderParameter("u_biome_tint", new GVector3(0.14f, 0.38f, 0.16f));
        mat.SetShaderParameter("u_biome_tint_strength", 0.0f);
        return mat;
    }
}
