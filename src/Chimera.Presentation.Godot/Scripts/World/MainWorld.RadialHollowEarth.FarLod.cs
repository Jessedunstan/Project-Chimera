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
/// 6-face Cube-to-Sphere Multi-LOD Quadtree for distant Radial Hollow Earth terrain (&gt;104m out to 10+ km)
/// plus camera-frustum &amp; underground-depth occlusion culling for active 16x16x16 voxel chunks.
/// Uses a single static shared 33x33 grid + skirt mesh rendered via GPU MultiMesh instancing and
/// 512x512x6 Texture2DArray height/normal/albedo displacement (0 CPU meshing stalls, 0B steady-state GC).
/// </summary>
public partial class MainWorld
{
    private const int FarLodGridSize = 33;
    private const int FarLodGridVertCount = FarLodGridSize * FarLodGridSize;
    private const int FarLodSkirtVertCount = FarLodGridSize * 4;
    private const int FarLodTotalVertCount = FarLodGridVertCount + FarLodSkirtVertCount;
    private const int FarLodMaxNodes = 2048;
    private const int FarLodReclaimHighWaterNodes = FarLodMaxNodes - 128;
    private const int FarLodReclaimTargetActiveNodes = FarLodMaxNodes - 512;
    private const int FarLodMaxQuads = FarLodMaxNodes / 4;
    private const int FarLodMaxInstances = 768;
    private const int FarLodFloatsPerInstance = 16;
    private const byte MacroCellFrustumOutside = 0;
    private const byte MacroCellFrustumInside = 1;
    private const byte MacroCellFrustumIntersecting = 2;

    private static readonly StringName UniformFarLodSphereCenter = new("u_sphere_center");
    private static readonly StringName UniformFarLodInnerRadius = new("u_inner_radius");
    private static readonly StringName UniformFarLodBiomeTint = new("u_biome_tint");
    private static readonly StringName UniformFarLodBiomeTintStrength = new("u_biome_tint_strength");

    private struct FarLodNode
    {
        public int Face;
        public int Level;
        public float UMin, UMax, VMin, VMax;
        public int FirstChild;
        public int LastUsedFrame;
        public SVector3 Center;
        public SVector3 CenterNormal;
        public float BoundingRadius;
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

    private readonly struct RadialChunkOcclusionInfo
    {
        public readonly float SurfR;
        public readonly float R;
        public readonly bool NearCaveArch;

        public RadialChunkOcclusionInfo(float surfR, float r, bool nearCaveArch)
        {
            SurfR = surfR;
            R = r;
            NearCaveArch = nearCaveArch;
        }
    }

    private readonly Dictionary<ChunkCoord, RadialChunkOcclusionInfo> _radialChunkOcclusionCache = new(1280);
    private readonly Dictionary<ChunkCoord, byte> _macroCellFrustumCache = new(256);
    private SVector3 _lastRadialCullCamPos = new(float.NaN, float.NaN, float.NaN);
    private SVector3 _lastRadialCullCamFwd = new(0.0f, 0.0f, -1.0f);
    private SVector3 _lastCullPlayerPos = new(float.NaN, float.NaN, float.NaN);
    private int _lastCullChunkCount = -1;
    private int _lastCullRefreshFrame = -1;

    private readonly FarLodNode[] _farLodNodes = new FarLodNode[FarLodMaxNodes];
    private readonly int[] _farLodFreeQuadStarts = new int[FarLodMaxQuads];
    private int _farLodNodeCount;
    private int _farLodFreeQuadCount;
    private SVector3 _lastFarLodCamPos;
    private SVector3 _lastFarLodCullCamPos = new(float.NaN, float.NaN, float.NaN);
    private SVector3 _lastFarLodCullFwd = new(0.0f, 0.0f, -1.0f);
    private bool _farLodNodesDirty = true;
    private bool _farLodInitialized;
    private int _farLodFrameCounter;
    private int _farLodMaxLevel = 6;

    private MultiMeshInstance3D? _farLodMultiMeshInst;
    private MultiMesh? _farLodMultiMesh;
    private ArrayMesh? _farLodSharedPatchMesh;
    private ShaderMaterial? _farLodMaterial;
    private readonly int[] _farLodPendingVisibleNodes = new int[FarLodMaxInstances];
    private readonly float[] _farLodBuffer = new float[FarLodMaxInstances * FarLodFloatsPerInstance];
    private int _farLodPendingVisibleCount;
    private GVector3 _lastFarLodSyncedBiomeTint = new(0.14f, 0.38f, 0.16f);
    private float _lastFarLodSyncedBiomeTintStrength;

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
            indices[w++] = a; indices[w++] = b; indices[w++] = s1;
            indices[w++] = a; indices[w++] = s1; indices[w++] = s0;

            int ta = ((FarLodGridSize - 1) * FarLodGridSize) + i, tb = ta + 1, ts0 = skTop + i, ts1 = ts0 + 1;
            indices[w++] = ta; indices[w++] = ts1; indices[w++] = tb;
            indices[w++] = ta; indices[w++] = ts0; indices[w++] = ts1;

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
        if (_farLodInitialized &&
            _farLodMultiMeshInst != null &&
            IsInstanceValid(_farLodMultiMeshInst) &&
            _farLodMultiMesh != null &&
            _farLodMaterial != null &&
            IsInstanceValid(_farLodMaterial))
        {
            return;
        }

        _farLodMaxLevel = _radialHollowConfig.InnerRadius >= 8000.0f
            ? 7
            : (_radialHollowConfig.InnerRadius >= 1500.0f ? 6 : 4);
        _farLodNodeCount = 0;
        _farLodFreeQuadCount = 0;
        for (int f = 0; f < 6; f++)
        {
            InitFarLodNode(_farLodNodeCount++, f, 0, -1.0f, 1.0f, -1.0f, 1.0f);
        }

        // Pre-warm Level 0, 1, and 2 across all 6 faces (6 + 24 + 96 = 126 nodes) for immediate full-sphere coverage.
        for (int i = 0; i < _farLodNodeCount && _farLodNodeCount + 4 <= FarLodMaxNodes; i++)
        {
            if (_farLodNodes[i].Level < 2 && _farLodNodes[i].FirstChild < 0)
            {
                SplitFarLodNodeChildren(i);
            }
        }

        _farLodSharedPatchMesh ??= BuildStaticFarLodPatchMesh();
        _farLodMaterial = CreateFarLodInstancedShaderMaterial(in _radialHollowConfig);
        EnsureRadialComputeHiZInitialized();
        ApplyBakedMacroTexturesToFarShellMaterial();

        _farLodMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = false,
            UseCustomData = true,
            InstanceCount = FarLodMaxInstances,
            Mesh = _farLodSharedPatchMesh
        };

        SVector3 sc = _radialHollowConfig.SphereCenter;
        float extent = _radialHollowConfig.EffectiveOuterRadius + _radialHollowConfig.ReliefAmplitude + 256.0f;
        var aabb = new Aabb(
            new GVector3(sc.X - extent, sc.Y - extent, sc.Z - extent),
            new GVector3(extent * 2.0f, extent * 2.0f, extent * 2.0f));

        if (_farLodMultiMeshInst != null && IsInstanceValid(_farLodMultiMeshInst))
        {
            _farLodMultiMeshInst.Multimesh = _farLodMultiMesh;
            _farLodMultiMeshInst.MaterialOverride = _farLodMaterial;
            _farLodMultiMeshInst.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            _farLodMultiMeshInst.CustomAabb = aabb;
            _farLodMultiMeshInst.ExtraCullMargin = extent;
        }
        else
        {
            _farLodMultiMeshInst = new MultiMeshInstance3D
            {
                Name = "RadialFarLodMultiMesh",
                Multimesh = _farLodMultiMesh,
                MaterialOverride = _farLodMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                CustomAabb = aabb,
                ExtraCullMargin = extent,
                Visible = true
            };
            _radialHollowRoot.AddChild(_farLodMultiMeshInst);
        }

        _farLodFrameCounter = 0;
        _farLodPendingVisibleCount = 0;
        for (int nodeIdx = 0; nodeIdx < _farLodNodeCount && _farLodPendingVisibleCount < FarLodMaxInstances; nodeIdx++)
        {
            if (_farLodNodes[nodeIdx].Level == 2)
            {
                _farLodPendingVisibleNodes[_farLodPendingVisibleCount++] = nodeIdx;
            }
        }
        UploadFarLodMultiMeshInstances(_farLodPendingVisibleCount);

        _farLodNodesDirty = true;
        _farLodInitialized = true;
        bool active = HasActiveFarLodCoverage();
        _farLodMultiMeshInst.Visible = active;
        if (active)
        {
            for (int q = 0; q < RadialShellQuadrantCount; q++)
            {
                MeshInstance3D? farInst = _radialFarShellQuadrants[q];
                if (farInst != null && IsInstanceValid(farInst) && farInst.Visible)
                {
                    farInst.Visible = false;
                }
            }
        }
    }

    private static ArrayMesh BuildStaticFarLodPatchMesh()
    {
        var verts = new GVector3[FarLodTotalVertCount];
        var norms = new GVector3[FarLodTotalVertCount];
        var uvs = new GVector2[FarLodTotalVertCount];
        var cols = new GColor[FarLodTotalVertCount];
        int[] indices = BuildFarLodPatchIndices();

        float invStep = 1.0f / (FarLodGridSize - 1);
        for (int iy = 0; iy < FarLodGridSize; iy++)
        {
            float v = iy * invStep;
            for (int ix = 0; ix < FarLodGridSize; ix++)
            {
                float u = ix * invStep;
                int idx = (iy * FarLodGridSize) + ix;
                verts[idx] = new GVector3(u, v, 0.0f);
                norms[idx] = GVector3.Up;
                uvs[idx] = new GVector2(u, v);
                cols[idx] = new GColor(1.0f, 1.0f, 1.0f, 1.0f);
            }
        }

        int skBot = FarLodGridVertCount;
        int skTop = skBot + FarLodGridSize;
        int skLeft = skTop + FarLodGridSize;
        int skRight = skLeft + FarLodGridSize;
        for (int i = 0; i < FarLodGridSize; i++)
        {
            float t = i * invStep;
            var skirtCol = new GColor(0.92f, 0.90f, 0.88f, 0.0f);
            verts[skBot + i] = new GVector3(t, 0.0f, 1.0f);
            norms[skBot + i] = GVector3.Up;
            uvs[skBot + i] = new GVector2(t, 0.0f);
            cols[skBot + i] = skirtCol;

            verts[skTop + i] = new GVector3(t, 1.0f, 1.0f);
            norms[skTop + i] = GVector3.Up;
            uvs[skTop + i] = new GVector2(t, 1.0f);
            cols[skTop + i] = skirtCol;

            verts[skLeft + i] = new GVector3(0.0f, t, 1.0f);
            norms[skLeft + i] = GVector3.Up;
            uvs[skLeft + i] = new GVector2(0.0f, t);
            cols[skLeft + i] = skirtCol;

            verts[skRight + i] = new GVector3(1.0f, t, 1.0f);
            norms[skRight + i] = GVector3.Up;
            uvs[skRight + i] = new GVector2(1.0f, t);
            cols[skRight + i] = skirtCol;
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Color] = cols;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private ShaderMaterial CreateFarLodInstancedShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 c = config.SphereCenter;
        Shader farShader = GD.Load<Shader>("res://Shaders/radial_far_lod.gdshader");
        var mat = new ShaderMaterial { Shader = farShader };
        mat.SetShaderParameter(UniformFarLodSphereCenter, new GVector3(c.X, c.Y, c.Z));
        mat.SetShaderParameter(UniformInnerHoleRadius, RadialFarShellHoleRadiusMeters);
        mat.SetShaderParameter(UniformFarLodInnerRadius, config.InnerRadius);
        mat.SetShaderParameter(UniformFarLodBiomeTint, _lastFarLodSyncedBiomeTint);
        mat.SetShaderParameter(UniformFarLodBiomeTintStrength, _lastFarLodSyncedBiomeTintStrength);
        mat.SetShaderParameter(UniformMacroFaceSize, (float)HiZFaceSize);
        mat.SetShaderParameter(UniformHasBakedMacroArrays, 0.0f);
        return mat;
    }

    private void SplitFarLodNodeChildren(int nodeIdx)
    {
        if (_farLodNodes[nodeIdx].FirstChild >= 0) return;
        if (_farLodFreeQuadCount == 0 && _farLodNodeCount + 4 > FarLodMaxNodes)
        {
            ReclaimDistantFarLodNodes(_lastFarLodCamPos, FarLodReclaimTargetActiveNodes, skipCurrentFrame: true);
            if (_farLodFreeQuadCount == 0 && _farLodNodeCount + 4 > FarLodMaxNodes) return;
        }

        int fc = _farLodFreeQuadCount > 0
            ? _farLodFreeQuadStarts[--_farLodFreeQuadCount]
            : AllocateFarLodQuadTail();
        ref readonly FarLodNode node = ref _farLodNodes[nodeIdx];
        float um = 0.5f * (node.UMin + node.UMax);
        float vm = 0.5f * (node.VMin + node.VMax);
        int f = node.Face, lvl = node.Level + 1;
        InitFarLodNode(fc + 0, f, lvl, node.UMin, um, node.VMin, vm);
        InitFarLodNode(fc + 1, f, lvl, um, node.UMax, node.VMin, vm);
        InitFarLodNode(fc + 2, f, lvl, node.UMin, um, vm, node.VMax);
        InitFarLodNode(fc + 3, f, lvl, um, node.UMax, vm, node.VMax);
        _farLodNodes[nodeIdx].FirstChild = fc;
    }

    private int AllocateFarLodQuadTail()
    {
        int fc = _farLodNodeCount;
        _farLodNodeCount += 4;
        return fc;
    }

    private int ActiveFarLodNodeCount => _farLodNodeCount - (_farLodFreeQuadCount * 4);

    private void ReclaimDistantFarLodNodes(SVector3 camPos, int targetActiveNodes, bool skipCurrentFrame = false)
    {
        if (ActiveFarLodNodeCount <= targetActiveNodes && _farLodFreeQuadCount > 0) return;

        // Pass 1: Collapse Level >= 2 split parents that are stale or well beyond the split-distance threshold.
        for (int i = 0; i < _farLodNodeCount && (ActiveFarLodNodeCount > targetActiveNodes || _farLodFreeQuadCount < 16); i++)
        {
            ref readonly FarLodNode node = ref _farLodNodes[i];
            if (node.Level < 2 || node.FirstChild < 0) continue;
            if (skipCurrentFrame && node.LastUsedFrame == _farLodFrameCounter) continue;

            float distToCam = SVector3.Distance(camPos, node.Center);
            bool beyondSplitDist = distToCam > MathF.Max(20.0f, node.BoundingRadius) * 3.1f;
            int childStart = node.FirstChild;
            int maxChildFrame = Math.Max(
                Math.Max(_farLodNodes[childStart + 0].LastUsedFrame, _farLodNodes[childStart + 1].LastUsedFrame),
                Math.Max(_farLodNodes[childStart + 2].LastUsedFrame, _farLodNodes[childStart + 3].LastUsedFrame));
            bool childrenStale = (_farLodFrameCounter - maxChildFrame) > 90;

            if (beyondSplitDist || childrenStale)
            {
                CollapseFarLodSubtree(i, skipCurrentFrame);
            }
        }

        // Pass 2: Single-pass age-bucket eviction if still above budget (O(N) instead of O(N^2)).
        if (ActiveFarLodNodeCount > targetActiveNodes || _farLodFreeQuadCount == 0)
        {
            for (int ageCutoff = 45; ageCutoff >= 0 && (ActiveFarLodNodeCount > targetActiveNodes || _farLodFreeQuadCount == 0); ageCutoff -= 15)
            {
                for (int i = 0; i < _farLodNodeCount && (ActiveFarLodNodeCount > targetActiveNodes || _farLodFreeQuadCount == 0); i++)
                {
                    ref readonly FarLodNode node = ref _farLodNodes[i];
                    if (node.Level < 2 || node.FirstChild < 0) continue;
                    if (skipCurrentFrame && node.LastUsedFrame == _farLodFrameCounter) continue;
                    int fc = node.FirstChild;
                    int maxChildFrame = Math.Max(
                        Math.Max(_farLodNodes[fc + 0].LastUsedFrame, _farLodNodes[fc + 1].LastUsedFrame),
                        Math.Max(_farLodNodes[fc + 2].LastUsedFrame, _farLodNodes[fc + 3].LastUsedFrame));
                    if ((_farLodFrameCounter - maxChildFrame) >= ageCutoff)
                    {
                        CollapseFarLodSubtree(i, skipCurrentFrame);
                    }
                }
            }
        }
    }

    private int CollapseFarLodSubtree(int parentIdx, bool skipCurrentFrame)
    {
        if (_farLodNodes[parentIdx].FirstChild < 0) return 0;
        if (skipCurrentFrame && _farLodNodes[parentIdx].LastUsedFrame == _farLodFrameCounter) return 0;

        Span<int> stack = stackalloc int[512];
        int sp = 0;
        stack[sp++] = parentIdx;
        int freedQuads = 0;

        while (sp > 0)
        {
            int idx = stack[--sp];
            int fc = _farLodNodes[idx].FirstChild;
            if (fc < 0) continue;

            if (skipCurrentFrame &&
                (_farLodNodes[fc + 0].LastUsedFrame == _farLodFrameCounter ||
                 _farLodNodes[fc + 1].LastUsedFrame == _farLodFrameCounter ||
                 _farLodNodes[fc + 2].LastUsedFrame == _farLodFrameCounter ||
                 _farLodNodes[fc + 3].LastUsedFrame == _farLodFrameCounter))
            {
                continue;
            }

            // Push any split children first; if they have children, re-visit idx only isn't needed
            // because freeing fc after checking its children never depends on parent order.
            for (int c = 0; c < 4; c++)
            {
                int childIdx = fc + c;
                if (_farLodNodes[childIdx].FirstChild >= 0 && sp < stack.Length)
                {
                    stack[sp++] = childIdx;
                }
            }

            _farLodNodes[idx].FirstChild = -1;
            for (int c = 0; c < 4; c++)
            {
                int childIdx = fc + c;
                if (_farLodNodes[childIdx].FirstChild < 0)
                {
                    _farLodNodes[childIdx].Level = 0;
                    _farLodNodes[childIdx].BoundingRadius = 0.0f;
                    _farLodNodes[childIdx].Center = _radialHollowConfig.SphereCenter;
                    _farLodNodes[childIdx].LastUsedFrame = 0;
                }
            }

            if (_farLodFreeQuadCount < _farLodFreeQuadStarts.Length)
            {
                _farLodFreeQuadStarts[_farLodFreeQuadCount++] = fc;
                freedQuads++;
            }
        }

        return freedQuads;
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
            LastUsedFrame = _farLodFrameCounter,
            Center = centerPos,
            CenterNormal = -dir,
            BoundingRadius = halfSpan + reliefPad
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
        SyncFarLodMaterialUniforms(playerPos);

        Span<Plane> frustum = stackalloc Plane[5];
        ExtractZeroAllocFrustumPlanes(cam, frustum);
        GVector3 gCamPos = cam.GlobalPosition;
        SVector3 camPos = new(gCamPos.X, gCamPos.Y, gCamPos.Z);
        _lastFarLodCamPos = camPos;
        GVector3 gCamFwd = -cam.GlobalTransform.Basis.Z.Normalized();
        SVector3 camFwd = new(gCamFwd.X, gCamFwd.Y, gCamFwd.Z);

        if (ActiveFarLodNodeCount >= FarLodReclaimHighWaterNodes)
        {
            ReclaimDistantFarLodNodes(camPos, FarLodReclaimTargetActiveNodes);
        }

        bool farLodMoved = _farLodNodesDirty ||
            !float.IsFinite(_lastFarLodCullCamPos.X) ||
            SVector3.DistanceSquared(camPos, _lastFarLodCullCamPos) >= (2.0f * 2.0f) ||
            SVector3.Dot(camFwd, _lastFarLodCullFwd) < 0.9995f;
        if (farLodMoved)
        {
            _lastFarLodCullCamPos = camPos;
            _lastFarLodCullFwd = camFwd;
            _farLodNodesDirty = false;

            UpdateRadialConcaveHiZCulling(camPos, camFwd, _farLodNodeCount);

            _farLodPendingVisibleCount = 0;
            for (int f = 0; f < 6; f++)
            {
                TraverseFarLodNode(f, camPos, playerPos, frustum);
            }

            UploadFarLodMultiMeshInstances(_farLodPendingVisibleCount);
        }
        if (_farLodMultiMeshInst != null && IsInstanceValid(_farLodMultiMeshInst))
        {
            _farLodMultiMeshInst.Visible = HasActiveFarLodCoverage();
        }

        UpdateRadialChunkOcclusionCulling(camPos, camFwd, playerPos, frustum);
        UpdateRadialShellQuadrantCulling(camPos, frustum);
    }

    private SVector3 _lastFarLodUniformPlayerPos = new(float.NaN, 0.0f, 0.0f);
    private int _lastFarLodTintSyncFrame = -60;

    private void SyncFarLodMaterialUniforms(SVector3 playerPos)
    {
        if (_farLodMaterial == null || !IsInstanceValid(_farLodMaterial)) return;
        if (!float.IsFinite(_lastFarLodUniformPlayerPos.X) || SVector3.DistanceSquared(playerPos, _lastFarLodUniformPlayerPos) > 1e-4f)
        {
            _lastFarLodUniformPlayerPos = playerPos;
            _farLodMaterial.SetShaderParameter(UniformPlayerPos, new GVector3(playerPos.X, playerPos.Y, playerPos.Z));
        }
        if ((_farLodFrameCounter - _lastFarLodTintSyncFrame) >= 30 &&
            _radialFarShellMaterial != null && IsInstanceValid(_radialFarShellMaterial))
        {
            _lastFarLodTintSyncFrame = _farLodFrameCounter;
            Variant tintVar = _radialFarShellMaterial.GetShaderParameter(UniformFarLodBiomeTint);
            if (tintVar.VariantType == Variant.Type.Vector3)
            {
                GVector3 tint = tintVar.AsVector3();
                if (tint != _lastFarLodSyncedBiomeTint)
                {
                    _lastFarLodSyncedBiomeTint = tint;
                    _farLodMaterial.SetShaderParameter(UniformFarLodBiomeTint, tint);
                }
            }
            Variant strengthVar = _radialFarShellMaterial.GetShaderParameter(UniformFarLodBiomeTintStrength);
            if (strengthVar.VariantType == Variant.Type.Float || strengthVar.VariantType == Variant.Type.Int)
            {
                float strength = strengthVar.AsSingle();
                if (MathF.Abs(strength - _lastFarLodSyncedBiomeTintStrength) > 1e-4f)
                {
                    _lastFarLodSyncedBiomeTintStrength = strength;
                    _farLodMaterial.SetShaderParameter(UniformFarLodBiomeTintStrength, strength);
                }
            }
        }
    }

    private void UploadFarLodMultiMeshInstances(int visibleCount)
    {
        if (_farLodMultiMesh == null) return;
        int clampedCount = Math.Clamp(visibleCount, 0, FarLodMaxInstances);
        for (int i = 0; i < clampedCount; i++)
        {
            ref readonly FarLodNode node = ref _farLodNodes[_farLodPendingVisibleNodes[i]];
            float skirtDepth = Math.Clamp(node.BoundingRadius * 0.04f, 2.0f, 14.0f);
            int o = i * FarLodFloatsPerInstance;
            _farLodBuffer[o + 0] = 1.0f;
            _farLodBuffer[o + 1] = 0.0f;
            _farLodBuffer[o + 2] = 0.0f;
            _farLodBuffer[o + 3] = node.Face;
            _farLodBuffer[o + 4] = 0.0f;
            _farLodBuffer[o + 5] = 1.0f;
            _farLodBuffer[o + 6] = 0.0f;
            _farLodBuffer[o + 7] = skirtDepth;
            _farLodBuffer[o + 8] = 0.0f;
            _farLodBuffer[o + 9] = 0.0f;
            _farLodBuffer[o + 10] = 1.0f;
            _farLodBuffer[o + 11] = node.Level;
            _farLodBuffer[o + 12] = node.UMin;
            _farLodBuffer[o + 13] = node.UMax;
            _farLodBuffer[o + 14] = node.VMin;
            _farLodBuffer[o + 15] = node.VMax;
        }
        if (clampedCount > 0)
        {
            RenderingServer.MultimeshSetBuffer(_farLodMultiMesh.GetRid(), _farLodBuffer);
        }
        _farLodMultiMesh.VisibleInstanceCount = clampedCount;
    }

    private void TraverseFarLodNode(int nodeIdx, SVector3 camPos, SVector3 playerPos, ReadOnlySpan<Plane> frustum)
    {
        ref FarLodNode node = ref _farLodNodes[nodeIdx];
        node.LastUsedFrame = _farLodFrameCounter;
        GVector3 gCenter = new(node.Center.X, node.Center.Y, node.Center.Z);
        for (int p = 0; p < 5; p++)
        {
            if (frustum[p].DistanceTo(gCenter) < -node.BoundingRadius) return;
        }

        float distToPlayer = SVector3.Distance(playerPos, node.Center);
        if (distToPlayer + node.BoundingRadius < RadialFarShellHoleRadiusMeters - 8.0f) return;
        if (IsFarLodNodeOccludedByConcaveHiZ(nodeIdx)) return;

        float distToCam = SVector3.Distance(camPos, node.Center);
        bool wantsSplit = node.Level < _farLodMaxLevel &&
            _farLodPendingVisibleCount + 16 < FarLodMaxInstances &&
            (node.BoundingRadius / MathF.Max(20.0f, distToCam)) > 0.36f;

        if (wantsSplit)
        {
            if (node.FirstChild < 0)
            {
                SplitFarLodNodeChildren(nodeIdx);
            }

            int childStart = _farLodNodes[nodeIdx].FirstChild;
            if (childStart >= 0)
            {
                for (int c = 0; c < 4; c++)
                {
                    TraverseFarLodNode(childStart + c, camPos, playerPos, frustum);
                }
                return;
            }
        }

        if (_farLodPendingVisibleCount < FarLodMaxInstances)
        {
            _farLodPendingVisibleNodes[_farLodPendingVisibleCount++] = nodeIdx;
        }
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

        float aboveWater = waterTableR - localR;
        float elevT = Math.Clamp(inwardH / MathF.Max(1.0f, rockStartH), 0f, 1.5f);
        float elevContour = 0.5f + 0.5f * MathF.Sin((inwardH * 0.42f) + (moist * 2.4f));
        float cliffStrata = 0.5f + 0.5f * MathF.Sin((inwardH * 0.78f) + (slope * 1.8f));
        float fineStrata = 0.5f + 0.5f * MathF.Sin(inwardH * 1.85f);
        float azBand = (cliffStrata * 0.72f) + (fineStrata * 0.28f);

        SVector3 rgb = biome switch
        {
            HollowBiomeKind.EmeraldJungle => SVector3.Lerp(
                SVector3.Lerp(new SVector3(0.08f, 0.27f, 0.12f), new SVector3(0.17f, 0.42f, 0.15f), moist),
                new SVector3(0.30f, 0.52f, 0.19f),
                Math.Clamp((elevT * 0.55f) + (elevContour * 0.22f) - (moist * 0.15f), 0f, 1f)),
            HollowBiomeKind.RedwoodHighlands => SVector3.Lerp(
                SVector3.Lerp(new SVector3(0.12f, 0.24f, 0.11f), new SVector3(0.20f, 0.34f, 0.14f), moist),
                new SVector3(0.36f, 0.26f, 0.15f),
                Math.Clamp((slope * 0.70f) + (elevT * 0.28f), 0f, 1f)),
            HollowBiomeKind.SunlitMesa => SVector3.Lerp(
                SVector3.Lerp(new SVector3(0.95f, 0.87f, 0.63f), new SVector3(0.87f, 0.72f, 0.45f), Math.Clamp(elevT * 0.45f + (1.0f - moist) * 0.35f, 0f, 1f)),
                SVector3.Lerp(new SVector3(0.25f, 0.12f, 0.08f), new SVector3(0.66f, 0.32f, 0.15f), azBand),
                Math.Clamp((slope - 0.18f) * 2.1f, 0f, 1f)),
            HollowBiomeKind.VolcanicBasalt => SVector3.Lerp(
                SVector3.Lerp(new SVector3(0.06f, 0.06f, 0.08f), new SVector3(0.17f, 0.13f, 0.12f), Math.Clamp(inwardH / 70f, 0f, 1f)),
                new SVector3(0.29f, 0.19f, 0.12f),
                Math.Clamp((cliffStrata * 0.45f) + (elevT * 0.35f), 0f, 0.75f)),
            HollowBiomeKind.AmethystCrystalGrove => SVector3.Lerp(
                SVector3.Lerp(new SVector3(0.17f, 0.10f, 0.35f), new SVector3(0.45f, 0.20f, 0.65f), moist),
                new SVector3(0.66f, 0.44f, 0.80f),
                Math.Clamp((elevT * 0.45f) + (slope * 0.35f), 0f, 1f)),
            _ => SVector3.Lerp(
                new SVector3(0.21f, 0.27f, 0.25f),
                new SVector3(0.44f, 0.46f, 0.49f),
                Math.Clamp((elevT * 0.65f) + (slope * 0.35f), 0f, 1f))
        };

        // Subtle topographic elevation contour shelf modulation
        float contourShade = 0.93f + (0.14f * elevContour);
        rgb *= contourShade;

        // River-corridor & low fluvial valley shading (above water table [0..5.5m], high moisture)
        if (aboveWater < 5.5f && slope < 0.48f && moist > 0.46f)
        {
            float corridorT = (1.0f - Math.Clamp(aboveWater / 5.5f, 0f, 1f)) * Math.Clamp((moist - 0.46f) / 0.34f, 0f, 1f) * (1.0f - Math.Clamp((slope - 0.22f) / 0.26f, 0f, 1f));
            SVector3 riparianCol = biome switch
            {
                HollowBiomeKind.SunlitMesa => new SVector3(0.32f, 0.48f, 0.24f),
                HollowBiomeKind.VolcanicBasalt => new SVector3(0.10f, 0.11f, 0.13f),
                HollowBiomeKind.AmethystCrystalGrove => new SVector3(0.22f, 0.30f, 0.48f),
                _ => new SVector3(0.11f, 0.35f, 0.15f)
            };
            rgb = SVector3.Lerp(rgb, riparianCol, corridorT * 0.68f);
        }

        if (aboveWater < 1.95f && slope < 0.62f)
        {
            float bankT = 1.0f - Math.Clamp(aboveWater / 1.95f, 0f, 1f);
            SVector3 wetBank = biome == HollowBiomeKind.VolcanicBasalt
                ? new SVector3(0.08f, 0.08f, 0.10f)
                : (biome == HollowBiomeKind.SunlitMesa ? new SVector3(0.76f, 0.62f, 0.40f) : new SVector3(0.90f, 0.85f, 0.72f));
            rgb = SVector3.Lerp(rgb, wetBank, bankT * 0.68f);
        }
        if (inwardH > rockStartH && biome != HollowBiomeKind.VolcanicBasalt)
        {
            float rockT = Math.Clamp((inwardH - rockStartH) / 24.0f, 0f, 1f);
            SVector3 rockTarget = biome == HollowBiomeKind.SunlitMesa
                ? SVector3.Lerp(new SVector3(0.24f, 0.11f, 0.08f), new SVector3(0.62f, 0.29f, 0.14f), azBand)
                : SVector3.Lerp(new SVector3(0.22f, 0.23f, 0.26f), new SVector3(0.42f, 0.41f, 0.39f), cliffStrata);
            rgb = SVector3.Lerp(rgb, rockTarget, rockT);
        }
        if (inwardH > snowStartH && biome == HollowBiomeKind.AlpinePeaks && slope < 0.55f)
        {
            rgb = SVector3.Lerp(rgb, new SVector3(0.84f, 0.89f, 0.95f), Math.Clamp((inwardH - snowStartH) / 24.0f, 0f, 1f));
        }
        if (slope > 0.34f && (inwardH <= snowStartH || biome != HollowBiomeKind.AlpinePeaks))
        {
            SVector3 steepTarget = biome == HollowBiomeKind.SunlitMesa
                ? SVector3.Lerp(new SVector3(0.22f, 0.10f, 0.07f), new SVector3(0.58f, 0.27f, 0.13f), azBand)
                : SVector3.Lerp(new SVector3(0.18f, 0.18f, 0.19f), new SVector3(0.38f, 0.36f, 0.33f), cliffStrata);
            rgb = SVector3.Lerp(rgb, steepTarget, Math.Clamp((slope - 0.34f) * 1.65f, 0f, 0.90f));
        }
        return new SVector3(Math.Clamp(rgb.X, 0f, 1f), Math.Clamp(rgb.Y, 0f, 1f), Math.Clamp(rgb.Z, 0f, 1f));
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

    private RadialChunkOcclusionInfo CacheAndGetRadialChunkOcclusionInfo(ChunkCoord coord, bool forceRecompute = false)
    {
        if (!forceRecompute && _radialChunkOcclusionCache.TryGetValue(coord, out RadialChunkOcclusionInfo cached))
        {
            return cached;
        }

        float cx = (coord.X * VoxelChunk.SizeX) + 8.0f;
        float cy = (coord.Y * VoxelChunk.SizeY) + 8.0f;
        float cz = (coord.Z * VoxelChunk.SizeZ) + 8.0f;
        SVector3 chunkPos = new(cx, cy, cz);
        SVector3 offset = chunkPos - _radialHollowConfig.SphereCenter;
        float r = offset.Length();
        if (r <= 1e-4f)
        {
            var zeroInfo = new RadialChunkOcclusionInfo(_radialHollowConfig.InnerRadius, 0.0f, false);
            _radialChunkOcclusionCache[coord] = zeroInfo;
            return zeroInfo;
        }

        SVector3 dir = offset / r;
        float surfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, dir);
        float deltaR = surfR - r;
        bool nearCaveArch = false;

        // Detect cave-entrance arches (archCrownSdf / portalVoidSdf) so terrain under half-open rock is never force-culled
        if (_radialHollowConfig.InnerRadius >= 100.0f &&
            _radialHollowConfig.CavernThreshold > 0.0f &&
            deltaR < -14.0f &&
            deltaR > -78.0f)
        {
            SVector3 refAx = MathF.Abs(dir.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
            SVector3 tanA = SVector3.Normalize(SVector3.Cross(refAx, dir));
            SVector3 tanB = SVector3.Cross(dir, tanA);
            float angOff = 18.0f / MathF.Max(100.0f, surfR);

            for (int s = 0; s < 5; s++)
            {
                SVector3 sDir = s switch
                {
                    1 => SVector3.Normalize(dir + tanA * angOff),
                    2 => SVector3.Normalize(dir - tanA * angOff),
                    3 => SVector3.Normalize(dir + tanB * angOff),
                    4 => SVector3.Normalize(dir - tanB * angOff),
                    _ => dir
                };
                float sSurfR = s == 0 ? surfR : HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, sDir);
                float sdfAbove = HollowSphereGenerator.EvaluateSdf(_radialHollowConfig.SphereCenter + (sDir * (sSurfR - 3.5f)), in _radialHollowConfig);
                float sdfThroat12 = HollowSphereGenerator.EvaluateSdf(_radialHollowConfig.SphereCenter + (sDir * (sSurfR + 12.0f)), in _radialHollowConfig);
                float sdfThroat24 = HollowSphereGenerator.EvaluateSdf(_radialHollowConfig.SphereCenter + (sDir * (sSurfR + 24.0f)), in _radialHollowConfig);
                if (sdfAbove < 3.2f || sdfThroat12 > -10.0f || sdfThroat24 > -18.0f)
                {
                    nearCaveArch = true;
                    break;
                }
            }
        }

        var info = new RadialChunkOcclusionInfo(surfR, r, nearCaveArch);
        _radialChunkOcclusionCache[coord] = info;
        return info;
    }

    private static byte EvaluateMacroCellFrustumState(ChunkCoord macroCoord, ReadOnlySpan<Plane> frustum)
    {
        const float macroSize = 64.0f;
        const float macroHalf = 32.0f;
        const float chunkCenterOffsetSpan = 24.0f;
        const float chunkRadius = 15.0f;
        GVector3 macroCenter = new(
            (macroCoord.X * macroSize) + macroHalf,
            (macroCoord.Y * macroSize) + macroHalf,
            (macroCoord.Z * macroSize) + macroHalf);

        bool allInside = true;
        for (int p = 0; p < 5; p++)
        {
            Plane plane = frustum[p];
            GVector3 n = plane.Normal;
            float rPush = (chunkCenterOffsetSpan * (MathF.Abs(n.X) + MathF.Abs(n.Y) + MathF.Abs(n.Z))) + chunkRadius;
            float dist = plane.DistanceTo(macroCenter);
            if (dist < -rPush)
            {
                return MacroCellFrustumOutside;
            }
            if (dist < rPush)
            {
                allInside = false;
            }
        }
        return allInside ? MacroCellFrustumInside : MacroCellFrustumIntersecting;
    }

    private bool ShouldRadialChunkBeVisible(ChunkCoord coord, SVector3 playerPos, ReadOnlySpan<Plane> frustum, bool cameraAboveSurface, ref int newOcclusionComputesRemaining, bool skipFrustum = false)
    {
        float cx = (coord.X * VoxelChunk.SizeX) + 8.0f;
        float cy = (coord.Y * VoxelChunk.SizeY) + 8.0f;
        float cz = (coord.Z * VoxelChunk.SizeZ) + 8.0f;
        if (!skipFrustum)
        {
            GVector3 gChunkCenter = new(cx, cy, cz);
            const float chunkRadius = 15.0f;
            for (int p = 0; p < 5; p++)
            {
                if (frustum[p].DistanceTo(gChunkCenter) < -chunkRadius) return false;
            }
        }
        if (cameraAboveSurface)
        {
            SVector3 chunkPos = new(cx, cy, cz);
            if (SVector3.DistanceSquared(chunkPos, playerPos) > 34.0f * 34.0f)
            {
                RadialChunkOcclusionInfo info;
                if (!_radialChunkOcclusionCache.TryGetValue(coord, out info))
                {
                    if (newOcclusionComputesRemaining <= 0)
                    {
                        return true;
                    }
                    newOcclusionComputesRemaining--;
                    info = CacheAndGetRadialChunkOcclusionInfo(coord);
                }
                if (info.R > 1e-4f)
                {
                    float cutoff = info.NearCaveArch ? -76.0f : -22.0f;
                    if ((info.SurfR - info.R) < cutoff) return false;
                }
            }
        }
        return true;
    }

    private void UpdateRadialChunkOcclusionCulling(SVector3 camPos, SVector3 camFwd, SVector3 playerPos, ReadOnlySpan<Plane> frustum)
    {
        int chunkCount = _radialChunkRids.Count;
        bool camMoved = !float.IsFinite(_lastRadialCullCamPos.X) ||
            SVector3.DistanceSquared(camPos, _lastRadialCullCamPos) >= (6.0f * 6.0f) ||
            SVector3.Dot(camFwd, _lastRadialCullCamFwd) < 0.9985f;
        bool playerMoved = !float.IsFinite(_lastCullPlayerPos.X) ||
            SVector3.DistanceSquared(playerPos, _lastCullPlayerPos) >= (6.0f * 6.0f);
        bool countChanged = chunkCount != _lastCullChunkCount;
        bool periodicSync = (_farLodFrameCounter - _lastCullRefreshFrame) >= 30;
        bool hasPendingUncached = _radialChunkOcclusionPending;
        if (!camMoved && !playerMoved && !countChanged && !periodicSync && !hasPendingUncached)
        {
            return;
        }

        _lastRadialCullCamPos = camPos;
        _lastRadialCullCamFwd = camFwd;
        _lastCullPlayerPos = playerPos;
        _lastCullChunkCount = chunkCount;
        _lastCullRefreshFrame = _farLodFrameCounter;

        SVector3 camOff = camPos - _radialHollowConfig.SphereCenter;
        float camR = camOff.Length();
        bool camAboveSurface = camR > 1e-4f &&
            (HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, camOff / camR) - camR) > 2.0f;
        int uncachedBudget = 12;
        _macroCellFrustumCache.Clear();
        foreach (var kvp in _radialChunkRids)
        {
            if (!IsInstanceValid(kvp.Value.Instance)) continue;
            ChunkCoord coord = kvp.Key;
            ChunkCoord macroCoord = new(coord.X >> 2, coord.Y >> 2, coord.Z >> 2);
            if (!_macroCellFrustumCache.TryGetValue(macroCoord, out byte macroState))
            {
                macroState = EvaluateMacroCellFrustumState(macroCoord, frustum);
                _macroCellFrustumCache[macroCoord] = macroState;
            }

            bool vis = macroState != MacroCellFrustumOutside && ShouldRadialChunkBeVisible(
                coord,
                playerPos,
                frustum,
                camAboveSurface,
                ref uncachedBudget,
                skipFrustum: macroState == MacroCellFrustumInside);
            if (kvp.Value.Instance.Visible != vis)
            {
                kvp.Value.Instance.Visible = vis;
            }
        }
        _radialChunkOcclusionPending = uncachedBudget == 0;
    }

    private bool _radialChunkOcclusionPending;

    private void ApplyUploadedChunkOcclusionVisibility(ChunkCoord coord, MeshInstance3D inst)
    {
        CacheAndGetRadialChunkOcclusionInfo(coord);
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
        int budget = 1;
        inst.Visible = ShouldRadialChunkBeVisible(coord, _radialHollowSnapshot.PlayerBody.Position, frustum, camAbove, ref budget);
    }

    private bool HasActiveFarLodCoverage()
    {
        return _farLodInitialized &&
            _farLodMultiMeshInst != null &&
            IsInstanceValid(_farLodMultiMeshInst) &&
            _farLodMultiMesh != null &&
            _radialHiZInitialized &&
            _radialBakedMacroHeightTexArray != null;
    }

    private void UpdateRadialShellQuadrantCulling(SVector3 camPos, ReadOnlySpan<Plane> frustum)
    {
        bool farLodActive = HasActiveFarLodCoverage();
        for (int q = 0; q < RadialShellQuadrantCount; q++)
        {
            MeshInstance3D? waterInst = _radialWaterShellQuadrants[q];
            if (waterInst != null && IsInstanceValid(waterInst))
            {
                bool vis = IsShellQuadrantVisible(camPos, _radialWaterShellQuadCenters[q], _radialWaterShellQuadRadii[q], frustum);
                if (waterInst.Visible != vis) waterInst.Visible = vis;
            }

            MeshInstance3D? farInst = _radialFarShellQuadrants[q];
            if (farInst != null && IsInstanceValid(farInst))
            {
                bool vis = !farLodActive && IsShellQuadrantVisible(camPos, _radialFarShellQuadCenters[q], _radialFarShellQuadRadii[q], frustum);
                if (farInst.Visible != vis) farInst.Visible = vis;
            }
        }
    }

    private bool IsShellQuadrantVisible(SVector3 camPos, GVector3 worldCenter, float radius, ReadOnlySpan<Plane> frustum)
    {
        if (radius <= 0.0f) return false;
        for (int p = 0; p < 5; p++)
        {
            if (frustum[p].DistanceTo(worldCenter) < -radius) return false;
        }
        SVector3 sCenter = new(worldCenter.X, worldCenter.Y, worldCenter.Z);
        return !IsSphereOccludedByConcaveHiZ(camPos, sCenter, radius);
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
            if (length(view_pos) >= 250.0) return fallback_depth;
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
                uniform sampler2DArray u_macro_albedo_array : filter_linear, repeat_disable;
                uniform sampler2DArray u_macro_normal_array : filter_linear, repeat_disable;
                uniform float u_has_baked_macro_arrays = 0.0;
                varying vec3 v_world_pos;
                varying vec3 v_local_pos;
                varying vec3 v_world_normal;
                varying vec2 v_uv;
                varying vec2 v_uv2;
                varying vec4 v_terrain_meta;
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
                float far_bayer4x4(vec2 p) {
                    ivec2 c = ivec2(mod(p, 4.0));
                    int x = c.x;
                    int y = c.y;
                    int b0 = ((x & 1) ^ (y & 1)) * 2 + (y & 1);
                    int b1 = (((x >> 1) & 1) ^ ((y >> 1) & 1)) * 2 + ((y >> 1) & 1);
                    return (float(b0 * 4 + b1) + 0.5) / 16.0;
                }
                void vertex() {
                    v_local_pos = VERTEX; v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    v_uv = UV;
                    v_uv2 = UV2;
                    float h_v = UV.x;
                    float contour_v = 0.5 + 0.5 * sin(h_v * 0.42 + (v_world_pos.x + v_world_pos.z) * 0.008);
                    float river_v = (1.0 - smoothstep(0.0, 6.8, max(0.0, h_v))) * (1.0 - smoothstep(0.18, 0.50, UV2.y)) * (1.0 - step(0.5, max(COLOR.a, UV2.x)));
                    v_terrain_meta = vec4(h_v, contour_v, river_v, 0.0);
                }
                void fragment() {
                    float view_dist = distance(v_world_pos, u_player_pos);
                    float hole_fade_lo = max(0.0, u_inner_hole_radius - 4.0);
                    float hole_fade_hi = u_inner_hole_radius + 8.0;
                    if (view_dist < hole_fade_lo) discard;
                    if (view_dist < hole_fade_hi) {
                        float hole_fade_t = smoothstep(hole_fade_lo, hole_fade_hi, view_dist);
                        if (hole_fade_t <= far_bayer4x4(FRAGCOORD.xy)) discard;
                    }

                    vec3 radial_up = normalize(u_sphere_center - v_world_pos);
                    vec3 w_n = normalize(v_world_normal);
                    float is_water = max(step(0.5, COLOR.a), step(0.5, v_uv2.x));

                    vec3 up_ref = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                    vec3 t1 = normalize(cross(up_ref, radial_up));
                    vec3 t2 = cross(radial_up, t1);
                    vec3 far_wind_dir = normalize(t1 * 0.82 + t2 * 0.57);
                    vec3 far_cross_dir = cross(radial_up, far_wind_dir);

                    float far_pixel_footprint = max(length(fwidth(v_world_pos)), 0.01);
                    float far_aa_med = 1.0 - smoothstep(2.2, 6.5, far_pixel_footprint);
                    float far_aa_micro = 1.0 - smoothstep(0.95, 2.80, far_pixel_footprint);
                    float far_aa_fine = 1.0 - smoothstep(0.28, 0.85, far_pixel_footprint);
                    float med_lod = (1.0 - smoothstep(420.0, 1650.0, view_dist)) * far_aa_med;
                    float micro_lod = (1.0 - smoothstep(140.0, 950.0, view_dist)) * far_aa_micro;
                    float fine_lod = (1.0 - smoothstep(65.0, 340.0, view_dist)) * far_aa_fine;

                    float macro_scale = u_inner_radius >= 1500.0 ? 0.0024 : 0.0085;
                    float detail_scale = u_inner_radius >= 1500.0 ? 0.015 : 0.042;
                    vec3 p_macro = v_world_pos * macro_scale;
                    vec4 m_grad = fn3_grad(p_macro);
                    float m0 = m_grad.x;
                    vec3 grad_macro_w = m_grad.yzw * macro_scale;

                    vec3 p_detail = v_world_pos * detail_scale + radial_up * (m0 * 1.8);
                    vec4 d_grad = (is_water < 0.5 && view_dist < 2200.0) ? fn3_grad(p_detail) : vec4(0.5, 0.0, 0.0, 0.0);
                    float d0 = d_grad.x;
                    vec3 grad_detail_w = d_grad.yzw * detail_scale;

                    float fbm2 = m0 * 0.64 + d0 * 0.36;
                    vec4 r1 = is_water < 0.5 ? fn3_grad(v_world_pos * 0.018) : vec4(0.5, 0.0, 0.0, 0.0);
                    vec4 r2 = (is_water < 0.5 && med_lod > 0.005) ? fn3_grad(v_world_pos * 0.075) : vec4(0.5, 0.0, 0.0, 0.0);
                    vec4 r3 = (is_water < 0.5 && micro_lod > 0.005) ? fn3_grad(v_world_pos * 0.32) : vec4(0.5, 0.0, 0.0, 0.0);
                    vec4 r4 = (is_water < 0.5 && fine_lod > 0.005) ? fn3_grad(v_world_pos * 1.15) : vec4(0.5, 0.0, 0.0, 0.0);
                    float rock_f1 = r1.x;
                    float rock_f2 = mix(0.5, r2.x, med_lod);
                    float rock_f3 = r3.x;
                    float rock_f4 = r4.x;
                    vec3 grad_f1 = r1.yzw * 0.018;
                    vec3 grad_f2 = r2.yzw * (0.075 * med_lod);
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

                    vec3 c_raw = COLOR.rgb;
                    float shore_slope = v_uv2.y;
                    float is_far_white_color = smoothstep(0.76, 0.88, c_raw.r)
                        * smoothstep(0.73, 0.85, c_raw.g)
                        * smoothstep(0.68, 0.78, c_raw.b)
                        * smoothstep(0.015, 0.055, c_raw.r - c_raw.b)
                        * (1.0 - smoothstep(0.12, 0.22, c_raw.r - c_raw.b));
                    float mesa_terracotta = smoothstep(0.30, 0.52, c_raw.r) * smoothstep(1.18, 1.60, c_raw.r / max(c_raw.g, 0.02)) * smoothstep(1.22, 1.85, c_raw.g / max(c_raw.b, 0.02));
                    float desert_ochre = smoothstep(0.56, 0.78, c_raw.r) * smoothstep(0.44, 0.68, c_raw.g) * smoothstep(0.16, 0.28, c_raw.r - c_raw.b) * smoothstep(0.09, 0.18, c_raw.g - c_raw.b);
                    float c_max = max(c_raw.r, max(c_raw.g, c_raw.b));
                    float far_amethyst_w = (1.0 - is_water) * smoothstep(1.08, 1.35, c_raw.b / max(c_raw.r, 0.02)) * smoothstep(1.35, 1.95, c_raw.b / max(c_raw.g, 0.02));
                    float far_mesa_w = (1.0 - is_water) * max(mesa_terracotta, desert_ochre);
                    float is_mesa_tint = smoothstep(0.30, 0.50, u_biome_tint.r) * smoothstep(1.35, 2.10, u_biome_tint.r / max(u_biome_tint.g, 0.02));
                    float near_biome_w = (1.0 - is_water) * (1.0 - smoothstep(140.0, 520.0, view_dist));
                    far_mesa_w = clamp(max(far_mesa_w, is_mesa_tint * near_biome_w * clamp(u_biome_tint_strength * 2.5, 0.0, 1.0)), 0.0, 1.0);
                    float far_shore_band = (1.0 - is_water) * (1.0 - far_mesa_w * 0.85) * smoothstep(-0.15, 0.25, height_above_sea) * (1.0 - smoothstep(2.4, 3.8, height_above_sea)) * (1.0 - smoothstep(0.24, 0.42, shore_slope));
                    float far_white_sand_w = clamp(max(is_far_white_color * (1.0 - is_water), far_shore_band), 0.0, 1.0);
                    float far_volcanic_w = (1.0 - is_water) * (1.0 - smoothstep(0.18, 0.28, c_max)) * (1.0 - far_amethyst_w) * (1.0 - far_mesa_w);
                    float far_jungle_w = clamp(1.0 - far_mesa_w - far_volcanic_w - far_amethyst_w, 0.0, 1.0);

                    // Distinct macro + medium ground bump layers underneath fine bump (grass turf vs dirt) + crisp brown dirt patch rim
                    float far_grass_region = far_jungle_w * (1.0 - far_white_sand_w) * (1.0 - is_water)
                        * smoothstep(0.04, 0.38, c_raw.g - c_raw.r * 0.60)
                        * (1.0 - smoothstep(0.30, 0.56, shore_slope));
                    float far_dirt_field = m0 * 0.42 + rock_f1 * 0.38 + rock_f2 * 0.20;
                    float far_dirt_patch = (1.0 - smoothstep(0.33, 0.49, far_dirt_field)) * far_grass_region;
                    float far_dirt_slope = far_jungle_w * (1.0 - far_white_sand_w) * (1.0 - is_water) * (1.0 - far_grass_region)
                        * (1.0 - smoothstep(0.42, 0.72, shore_slope));
                    float far_dirt_w = clamp(far_dirt_patch + far_dirt_slope, 0.0, 1.0);
                    float far_turf_w = clamp(far_grass_region - far_dirt_patch, 0.0, 1.0);
                    float far_patch_delta = far_dirt_field - 0.41;
                    float far_patch_rim = exp(-(far_patch_delta * far_patch_delta) * 185.0) * far_grass_region;
                    vec3 grad_far_patch = grad_macro_w * 0.42 + grad_f1 * 0.38 + grad_f2 * 0.20;
                    vec3 far_patch_rim_grad = -far_patch_delta * 22.0 * far_patch_rim * grad_far_patch;

                    float frac_sign = (rock_f2 - 0.5) / sqrt((rock_f2 - 0.5) * (rock_f2 - 0.5) + 0.015);
                    vec3 rock_grad = grad_f1 * 12.0 + grad_f2 * 5.2 + grad_f3 * 1.65 + grad_f4 * 0.45 + grad_strata * 2.6 + (frac_sign * grad_f2 * 3.2);
                    float grass_swale = dot(v_world_pos, far_wind_dir) * 0.24 + rock_f1 * 2.8;
                    vec3 far_grass_macro_med = grad_macro_w * 28.0 + grad_f1 * 9.5 + (cos(grass_swale) * (0.24 * far_wind_dir + grad_f1 * 2.8)) * 0.26
                                             + grad_detail_w * 9.0 + grad_f2 * 3.8;
                    float far_clod_s = (rock_f2 - 0.5) / sqrt((rock_f2 - 0.5) * (rock_f2 - 0.5) + 0.018);
                    float far_rill_s = (rock_f1 - 0.5) / sqrt((rock_f1 - 0.5) * (rock_f1 - 0.5) + 0.025);
                    vec3 far_dirt_macro_med = grad_macro_w * 42.0 + far_rill_s * grad_f1 * 15.0 + grad_detail_w * 16.0 + far_clod_s * grad_f2 * 7.8;
                    vec3 far_soil_fine = grad_f3 * mix(1.35, 2.15, far_dirt_w) + grad_f4 * mix(0.40, 0.72, far_dirt_w);
                    vec3 far_soil_grad = (far_grass_macro_med * far_turf_w) + (far_dirt_macro_med * far_dirt_w) + far_soil_fine * (far_turf_w + far_dirt_w) + far_patch_rim_grad;
                    vec3 ground_grad = mix(rock_grad, far_soil_grad, clamp(far_turf_w + far_dirt_w, 0.0, 1.0));

                    vec3 rock_pert_world = (ground_grad - w_n * dot(w_n, ground_grad)) * (1.0 - is_water);
                    vec3 m_tang = m_grad.yzw - w_n * dot(w_n, m_grad.yzw);
                    vec3 d_tang = d_grad.yzw - w_n * dot(w_n, d_grad.yzw);
                    vec3 macro_pert_world = -(m_tang * 0.4375 + d_tang * 0.21) * (1.0 - is_water * 0.88);
                    vec3 pert_world = macro_pert_world - rock_pert_world;
                    float pert_len = length(pert_world);
                    if (pert_len > 0.92) pert_world *= (0.92 / pert_len);
                    vec3 n_world_pert = normalize(w_n + pert_world);
                    if (u_has_baked_macro_arrays > 0.5 && view_dist > 260.0) {
                        vec3 b_dir = normalize(v_world_pos - u_sphere_center);
                        vec3 bad = abs(b_dir);
                        int bface = 0;
                        float bu = 0.0, bv = 0.0;
                        if (bad.x >= bad.y && bad.x >= bad.z) {
                            bface = b_dir.x >= 0.0 ? 0 : 1;
                            bu = (b_dir.x >= 0.0 ? b_dir.z : -b_dir.z) / bad.x;
                            bv = b_dir.y / bad.x;
                        } else if (bad.y >= bad.x && bad.y >= bad.z) {
                            bface = b_dir.y >= 0.0 ? 2 : 3;
                            bu = b_dir.x / bad.y;
                            bv = (b_dir.y >= 0.0 ? b_dir.z : -b_dir.z) / bad.y;
                        } else {
                            bface = b_dir.z >= 0.0 ? 4 : 5;
                            bu = (b_dir.z >= 0.0 ? -b_dir.x : b_dir.x) / bad.z;
                            bv = b_dir.y / bad.z;
                        }
                        vec3 baked_n = texture(u_macro_normal_array, vec3(bu * 0.5 + 0.5, bv * 0.5 + 0.5, float(bface))).xyz * 2.0 - 1.0;
                        float macro_blend = smoothstep(260.0, 960.0, view_dist) * (1.0 - is_water);
                        n_world_pert = normalize(mix(n_world_pert, normalize(baked_n), macro_blend * 0.35));
                    }
                    NORMAL = normalize((VIEW_MATRIX * vec4(n_world_pert, 0.0)).xyz);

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

                    float slope_dot = clamp(dot(n_world_pert, radial_up), 0.0, 1.0);
                    float elev_contour_band = 0.5 + 0.5 * sin(height_above_sea * 0.42 + rock_f1 * 2.4 + (v_terrain_meta.y - 0.5) * 0.65);
                    float elev_tier = smoothstep(4.0, 78.0, max(0.0, height_above_sea));
                    float mesa_cliff_w = clamp(max(1.0 - smoothstep(0.42, 0.80, slope_dot), smoothstep(0.32, 0.60, shore_slope)) + smoothstep(24.0, 56.0, height_above_sea) * (1.0 - smoothstep(0.62, 0.92, slope_dot)) * 0.65, 0.0, 1.0);
                    float az_strata_a = 0.5 + 0.5 * sin(height_above_sea * 0.64 + rock_f1 * 3.6 + rock_f2 * 1.1);
                    float az_strata_b = 0.5 + 0.5 * sin(height_above_sea * 1.95 + rock_f2 * 2.2);
                    float az_band = clamp(az_strata_a * 0.72 + az_strata_b * 0.28, 0.0, 1.0);
                    vec3 desert_sand_pal = mix(vec3(0.84, 0.67, 0.40), vec3(0.95, 0.88, 0.64), clamp(fbm2 * 0.62 + (0.5 + 0.5 * far_rip_wave) * 0.26 + elev_contour_band * 0.12, 0.0, 1.0));
                    desert_sand_pal = mix(desert_sand_pal, vec3(0.98, 0.93, 0.74), smoothstep(0.62, 0.92, fbm2) * 0.42);
                    vec3 arizona_cliff_col = mix(vec3(0.22, 0.10, 0.07), vec3(0.44, 0.18, 0.10), smoothstep(0.18, 0.52, az_band));
                    arizona_cliff_col = mix(arizona_cliff_col, vec3(0.68, 0.33, 0.15), smoothstep(0.50, 0.80, az_band));
                    arizona_cliff_col = mix(arizona_cliff_col, vec3(0.82, 0.56, 0.34), smoothstep(0.82, 0.97, az_band) * 0.72);
                    vec3 mesa_canyon_col = mix(desert_sand_pal, arizona_cliff_col, mesa_cliff_w);

                    vec3 far_base_col = mix(c_raw, mesa_canyon_col, far_mesa_w);
                    if (u_has_baked_macro_arrays > 0.5 && view_dist > 320.0) {
                        vec3 c_bdir = normalize(v_world_pos - u_sphere_center);
                        vec3 cbad = abs(c_bdir);
                        int cbface = 0;
                        float cbu = 0.0, cbv = 0.0;
                        if (cbad.x >= cbad.y && cbad.x >= cbad.z) {
                            cbface = c_bdir.x >= 0.0 ? 0 : 1;
                            cbu = (c_bdir.x >= 0.0 ? c_bdir.z : -c_bdir.z) / cbad.x;
                            cbv = c_bdir.y / cbad.x;
                        } else if (cbad.y >= cbad.x && cbad.y >= cbad.z) {
                            cbface = c_bdir.y >= 0.0 ? 2 : 3;
                            cbu = c_bdir.x / cbad.y;
                            cbv = (c_bdir.y >= 0.0 ? c_bdir.z : -c_bdir.z) / cbad.y;
                        } else {
                            cbface = c_bdir.z >= 0.0 ? 4 : 5;
                            cbu = (c_bdir.z >= 0.0 ? -c_bdir.x : c_bdir.x) / cbad.z;
                            cbv = c_bdir.y / cbad.z;
                        }
                        vec3 baked_albedo = texture(u_macro_albedo_array, vec3(cbu * 0.5 + 0.5, cbv * 0.5 + 0.5, float(cbface))).rgb;
                        far_base_col = mix(far_base_col, baked_albedo, smoothstep(320.0, 1100.0, view_dist) * (1.0 - is_water) * (1.0 - far_mesa_w * 0.85) * 0.40);
                    }
                    vec3 far_dirt_col = mix(vec3(0.20, 0.13, 0.08), vec3(0.34, 0.22, 0.13), rock_f2 * 0.55 + rock_f3 * 0.45);
                    far_base_col = mix(far_base_col, far_dirt_col, far_dirt_patch * 0.86) * mix(1.0, 0.74, far_patch_rim * 0.85);
                    // Multi-tone island biome modulation & river-corridor shading
                    vec3 jungle_multi_tone = mix(vec3(0.84, 0.96, 0.96), vec3(1.18, 1.12, 0.84), clamp(rock_f1 * 0.55 + elev_tier * 0.45, 0.0, 1.0));
                    far_base_col *= mix(vec3(1.0), jungle_multi_tone, far_jungle_w * (1.0 - far_white_sand_w) * (1.0 - is_water) * 0.65);
                    float river_meander = smoothstep(0.30, 0.72, rock_f1 * 0.58 + m0 * 0.42);
                    float river_corr_w = clamp(max(v_terrain_meta.z, (1.0 - smoothstep(0.0, 6.2, max(0.0, height_above_sea))) * (1.0 - smoothstep(0.20, 0.48, shore_slope)) * (1.0 - is_water)) * river_meander, 0.0, 1.0);
                    vec3 river_corr_col = mix(vec3(0.10, 0.32, 0.15), vec3(0.30, 0.48, 0.22), far_mesa_w);
                    river_corr_col = mix(river_corr_col, vec3(0.10, 0.11, 0.13), far_volcanic_w);
                    far_base_col = mix(far_base_col, river_corr_col, river_corr_w * 0.55);
                    // Strata-banded steep rock cliffs on non-mesa islands
                    float non_mesa_cliff = (1.0 - smoothstep(0.36, 0.80, slope_dot)) * (1.0 - is_water) * (1.0 - far_mesa_w);
                    vec3 generic_cliff_strata = mix(vec3(0.20, 0.21, 0.24), vec3(0.45, 0.43, 0.39), clamp(strata_band * 0.7 + (0.5 + 0.5 * sin(strata_phase * 2.6)) * 0.3, 0.0, 1.0));
                    far_base_col = mix(far_base_col, generic_cliff_strata, non_mesa_cliff * 0.58);
                    if (is_water < 0.5 && u_biome_tint_strength > 0.01) {
                        far_base_col = mix(far_base_col, u_biome_tint, near_biome_w * u_biome_tint_strength * (1.0 - far_white_sand_w) * (1.0 - far_dirt_patch * 0.75) * (1.0 - far_mesa_w * 0.60));
                    }
                    float contour_shade = mix(0.92, 1.08, elev_contour_band) * mix(1.0, 1.12, elev_tier * smoothstep(0.45, 0.85, slope_dot));
                    float sun_shade = clamp((0.62 + 0.34 * slope_dot + (fbm2 - 0.5) * 0.24 + (rock_f2 - 0.5) * 0.14) * cloud_shadow * contour_shade, 0.24, 1.02);
                    float cliff_strata = mix(1.0, 0.78 + 0.28 * strata_band, (1.0 - slope_dot) * (1.0 - is_water));
                    float water_ripple = clamp(0.90 + 0.10 * sin(v_world_pos.x * 0.03 + v_world_pos.z * 0.03 + m0 * 4.0), 0.76, 0.98);
                    float desert_flat_w = far_mesa_w * (1.0 - mesa_cliff_w) * (1.0 - is_water);
                    float desert_sun_shade = clamp((0.84 + 0.18 * slope_dot) * mix(0.78, 1.0, cloud_shadow) * mix(0.94, 1.06, elev_contour_band), 0.56, 1.06);
                    float land_shade = mix(rock_mod * cliff_strata * sun_shade, desert_sun_shade, desert_flat_w);
                    vec3 lit_col = clamp(far_base_col * mix(land_shade, water_ripple * mix(0.82, 1.0, cloud_shadow), is_water), 0.0, 1.0);
                    float rock_strata_albedo = clamp(mix(0.78, 1.10, strata_band * 0.6 + rock_f2 * 0.4) * mix(0.88, 1.04, rock_f1), 0.72, 1.10);
                    lit_col = clamp(lit_col * mix(rock_strata_albedo, 1.0, max(is_water, desert_flat_w)), 0.0, 1.0);
                    float far_sand_wet = 1.0 - smoothstep(0.0, 0.95, max(0.0, height_above_sea));
                    float far_shore_wet = (1.0 - is_water) * smoothstep(-1.1, 0.0, height_above_sea) * (1.0 - smoothstep(0.15, 1.85, height_above_sea)) * (1.0 - smoothstep(0.42, 0.78, shore_slope));
                    lit_col *= mix(1.0, 0.56, far_shore_wet * (1.0 - far_white_sand_w) * (1.0 - desert_flat_w * 0.65));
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
                    vec3 mesa_haze = mix(vec3(0.76, 0.62, 0.40), vec3(0.90, 0.78, 0.54), mie * 0.75);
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
                    matte_rough = mix(matte_rough, 0.80, far_dirt_w * 0.85);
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
                    float land_spec = mix(0.12, 0.20, far_dirt_w);
                    float base_spec = mix(mix(land_spec, mix(0.28, 0.52, far_sand_wet), far_white_sand_w), mix(0.55, 0.18, far_water_damp), is_water);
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
        mat.SetShaderParameter("u_has_baked_macro_arrays", 0.0f);
        return mat;
    }
}
