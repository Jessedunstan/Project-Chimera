using System;
using System.Runtime.InteropServices;
using Chimera.Core.HollowEarthRadial;
using Godot;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// RenderingDevice + 6-layer cube-sphere RDTexture2DArray Concave Hi-Z Indirect Compute pipeline
/// for opposite-hemisphere ridge occlusion culling and macro/far normal + albedo baking.
/// Falls back cleanly to a precomputed CPU 6-face Hi-Z min-radius mip pyramid when running
/// headless (<c>DisplayServer == "headless"</c>) or when <c>RenderingDevice</c> is unavailable.
/// </summary>
public partial class MainWorld
{
    private const int HiZFaceSize = 512;
    private const int HiZMipLevels = 10; // 512 -> 256 -> 128 -> 64 -> 32 -> 16 -> 8 -> 4 -> 2 -> 1
    private const int HiZLayerTexels = HiZFaceSize * HiZFaceSize;
    private const int HiZMaxCandidates = FarLodMaxNodes;

    private static readonly StringName UniformMacroAlbedoArray = new("u_macro_albedo_array");
    private static readonly StringName UniformMacroNormalArray = new("u_macro_normal_array");
    private static readonly StringName UniformMacroHeightArray = new("u_macro_height_array");
    private static readonly StringName UniformMacroFaceSize = new("u_macro_face_size");
    private static readonly StringName UniformHasBakedMacroArrays = new("u_has_baked_macro_arrays");

    private bool _radialHiZInitialized;
    private bool _radialHiZGpuActive;
    private ulong _radialHiZConfigSeed;
    private float _radialHiZConfigInnerR;

    // CPU fallback 6-face Hi-Z min-radius mip pyramid (also serves as fast close-range check)
    private readonly float[][] _cpuHiZMips = CreateCpuHiZMips();
    private readonly bool[] _farLodHiZVisible = new bool[HiZMaxCandidates];

    // Pre-allocated host-staging buffers (0B steady-state GC)
    private readonly float[] _hiZCandidatesFloats = new float[HiZMaxCandidates * 8];
    private readonly byte[] _hiZCandidatesBytes = new byte[HiZMaxCandidates * 32];
    private readonly byte[] _hiZParamsBytes = new byte[64];
    private readonly byte[] _hiZIndirectResetBytes = new byte[16];
    private readonly byte[] _hiZVisibilityBytes = new byte[HiZMaxCandidates * 4];
    private readonly float[][] _hiZSrcFloatFaces = CreateHiZSrcFloatFaces();
    private readonly byte[][] _hiZSrcByteFaces = CreateHiZSrcByteFaces();
    private readonly byte[] _hiZBakeImgBytesA = new byte[HiZLayerTexels * 4];
    private readonly byte[] _hiZBakeImgBytesN = new byte[HiZLayerTexels * 4];
    private readonly byte[] _hiZBakeImgBytesH = new byte[HiZLayerTexels * 4];
    private readonly byte[] _hiZPushConstScratch = new byte[32];
    private SVector3 _lastHiZCullCamPos = new(float.NaN, float.NaN, float.NaN);
    private SVector3 _lastHiZCullCamFwd = new(0.0f, 0.0f, -1.0f);
    private int _lastHiZCullNodeCount = -1;

    // GPU RenderingDevice + 6-layer RDTexture2DArray resources
    private RenderingDevice? _hiZRd;
    private Rid _rdMacroSrcArray;
    private Rid _rdMacroAlbedoArray;
    private Rid _rdMacroNormalArray;
    private Rid _rdMacroHeightArray;
    private Rid _rdHiZArray;
    private Rid _rdHiZScratchArray;
    private Rid _rdHiZSampler;
    private readonly Rid[,] _rdHiZMipLayerSlices = new Rid[HiZMipLevels, 6];
    private readonly Rid[,] _rdHiZScratchMipSlices = new Rid[HiZMipLevels, 6];

    private Rid _rdBakeShader;
    private Rid _rdBakePipeline;
    private readonly Rid[] _rdBakeUniformSets = new Rid[6];

    private Rid _rdDownsampleShader;
    private Rid _rdDownsamplePipeline;
    private readonly Rid[,] _rdDownsampleUniformSets = new Rid[HiZMipLevels, 6];

    private Rid _rdPrepShader;
    private Rid _rdPrepPipeline;
    private Rid _rdCullShader;
    private Rid _rdCullPipeline;
    private Rid _rdPrepUniformSet;
    private Rid _rdCullUniformSet;

    private Rid _bufHiZParams;
    private Rid _bufHiZCandidates;
    private Rid _bufHiZActiveIndices;
    private Rid _bufHiZIndirectArgs;
    private Rid _bufHiZVisibility;

    private Texture2DArray? _radialBakedMacroAlbedoTexArray;
    private Texture2DArray? _radialBakedMacroNormalTexArray;
    private Texture2DArray? _radialBakedMacroHeightTexArray;

    private static float[][] CreateHiZSrcFloatFaces()
    {
        var arr = new float[6][];
        for (int f = 0; f < 6; f++) arr[f] = new float[HiZLayerTexels * 4];
        return arr;
    }

    private static byte[][] CreateHiZSrcByteFaces()
    {
        var arr = new byte[6][];
        for (int f = 0; f < 6; f++) arr[f] = new byte[HiZLayerTexels * 16];
        return arr;
    }

    private static float[][] CreateCpuHiZMips()
    {
        var mips = new float[HiZMipLevels][];
        int dim = HiZFaceSize;
        for (int m = 0; m < HiZMipLevels; m++)
        {
            mips[m] = new float[6 * dim * dim];
            dim = Math.Max(1, dim >> 1);
        }
        return mips;
    }

    private void EnsureRadialComputeHiZInitialized()
    {
        if (_radialHiZInitialized &&
            _radialHiZConfigSeed == _radialHollowConfig.Seed &&
            MathF.Abs(_radialHiZConfigInnerR - _radialHollowConfig.InnerRadius) < 0.1f)
        {
            return;
        }

        DisposeRadialComputeHiZResources();

        _radialHiZConfigSeed = _radialHollowConfig.Seed;
        _radialHiZConfigInnerR = _radialHollowConfig.InnerRadius;
        Array.Fill(_farLodHiZVisible, true);
        _lastHiZCullCamPos = new SVector3(float.NaN, float.NaN, float.NaN);
        _lastHiZCullNodeCount = -1;

        var srcLayers = new global::Godot.Collections.Array<byte[]>();
        float[] mip0 = _cpuHiZMips[0];
        HollowSphereConfig cfgSnapshot = _radialHollowConfig;

        const int stripsPerFace = 8;
        int rowsPerStrip = HiZFaceSize / stripsPerFace;
        System.Threading.Tasks.Parallel.For(0, 6 * stripsPerFace, stripIdx =>
        {
            int face = stripIdx / stripsPerFace;
            int strip = stripIdx % stripsPerFace;
            int yStart = strip * rowsPerStrip;
            int yEnd = strip == stripsPerFace - 1 ? HiZFaceSize : yStart + rowsPerStrip;

            SVector3 fn = s_farLodFaceNormals[face];
            SVector3 fu = s_farLodFaceU[face];
            SVector3 fv = s_farLodFaceV[face];
            int layerBase = face * HiZLayerTexels;
            float[] srcFloats = _hiZSrcFloatFaces[face];
            float invSpan = 2.0f / (HiZFaceSize - 1);

            for (int iy = yStart; iy < yEnd; iy++)
            {
                float tv = (iy * invSpan) - 1.0f;
                for (int ix = 0; ix < HiZFaceSize; ix++)
                {
                    float tu = (ix * invSpan) - 1.0f;
                    SVector3 dir = SVector3.Normalize(fn + (fu * tu) + (fv * tv));
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in cfgSnapshot, dir);
                    HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in cfgSnapshot, dir, out _, out float moist, out _);
                    float inwardH = cfgSnapshot.InnerRadius - localR;

                    int texIdx = (iy * HiZFaceSize) + ix;
                    mip0[layerBase + texIdx] = localR;

                    int f4 = texIdx * 4;
                    srcFloats[f4 + 0] = localR;
                    srcFloats[f4 + 1] = (float)biome;
                    srcFloats[f4 + 2] = moist;
                    srcFloats[f4 + 3] = inwardH;
                }
            }
        });

        for (int face = 0; face < 6; face++)
        {
            Buffer.BlockCopy(_hiZSrcFloatFaces[face], 0, _hiZSrcByteFaces[face], 0, _hiZSrcByteFaces[face].Length);
            srcLayers.Add(_hiZSrcByteFaces[face]);
        }

        BuildCpuConcaveHiZMipsFromMip0();

        if (DisplayServer.GetName() != "headless")
        {
            try
            {
                InitializeRadialHiZGpuPipeline(srcLayers);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[RadialComputeHiZ] Vulkan RDTexture2DArray init fallback to CPU Hi-Z: {ex.Message}");
                DisposeRadialComputeHiZResources();
                _radialHiZGpuActive = false;
            }
        }

        if (!_radialHiZGpuActive)
        {
            BakeCpuMacroNormalAlbedoArrays(_hiZSrcFloatFaces[0], srcLayers);
        }

        ApplyBakedMacroTexturesToFarShellMaterial();
        _radialHiZInitialized = true;
    }

    private void BuildCpuConcaveHiZMipsFromMip0()
    {
        int srcDim = HiZFaceSize;
        for (int m = 1; m < HiZMipLevels; m++)
        {
            int dstDim = Math.Max(1, srcDim >> 1);
            float[] src = _cpuHiZMips[m - 1];
            float[] dst = _cpuHiZMips[m];
            int srcLayerStride = srcDim * srcDim;
            int dstLayerStride = dstDim * dstDim;

            for (int f = 0; f < 6; f++)
            {
                int sb = f * srcLayerStride;
                int db = f * dstLayerStride;
                for (int y = 0; y < dstDim; y++)
                {
                    int sy = y * 2;
                    for (int x = 0; x < dstDim; x++)
                    {
                        int sx = x * 2;
                        float r00 = src[sb + (sy * srcDim) + sx];
                        float r10 = src[sb + (sy * srcDim) + Math.Min(srcDim - 1, sx + 1)];
                        float r01 = src[sb + (Math.Min(srcDim - 1, sy + 1) * srcDim) + sx];
                        float r11 = src[sb + (Math.Min(srcDim - 1, sy + 1) * srcDim) + Math.Min(srcDim - 1, sx + 1)];
                        dst[db + (y * dstDim) + x] = MathF.Min(MathF.Min(r00, r10), MathF.Min(r01, r11));
                    }
                }
            }
            srcDim = dstDim;
        }
    }

    private void InitializeRadialHiZGpuPipeline(global::Godot.Collections.Array<byte[]> srcLayers)
    {
        _hiZRd = RenderingServer.CreateLocalRenderingDevice();
        if (_hiZRd == null)
        {
            _radialHiZGpuActive = false;
            return;
        }

        var macroSrcFmt = new RDTextureFormat
        {
            TextureType = RenderingDevice.TextureType.Type2DArray,
            Format = RenderingDevice.DataFormat.R32G32B32A32Sfloat,
            Width = HiZFaceSize,
            Height = HiZFaceSize,
            Depth = 1,
            ArrayLayers = 6,
            Mipmaps = 1,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit |
                        RenderingDevice.TextureUsageBits.StorageBit |
                        RenderingDevice.TextureUsageBits.CanUpdateBit
        };
        _rdMacroSrcArray = _hiZRd.TextureCreate(macroSrcFmt, new RDTextureView(), srcLayers);

        var rgbaArrayFmt = new RDTextureFormat
        {
            TextureType = RenderingDevice.TextureType.Type2DArray,
            Format = RenderingDevice.DataFormat.R8G8B8A8Unorm,
            Width = HiZFaceSize,
            Height = HiZFaceSize,
            Depth = 1,
            ArrayLayers = 6,
            Mipmaps = 1,
            UsageBits = RenderingDevice.TextureUsageBits.StorageBit |
                        RenderingDevice.TextureUsageBits.SamplingBit |
                        RenderingDevice.TextureUsageBits.CanCopyFromBit
        };
        _rdMacroAlbedoArray = _hiZRd.TextureCreate(rgbaArrayFmt, new RDTextureView());
        _rdMacroNormalArray = _hiZRd.TextureCreate(rgbaArrayFmt, new RDTextureView());

        var heightArrayFmt = new RDTextureFormat
        {
            TextureType = RenderingDevice.TextureType.Type2DArray,
            Format = RenderingDevice.DataFormat.R32Sfloat,
            Width = HiZFaceSize,
            Height = HiZFaceSize,
            Depth = 1,
            ArrayLayers = 6,
            Mipmaps = 1,
            UsageBits = RenderingDevice.TextureUsageBits.StorageBit |
                        RenderingDevice.TextureUsageBits.SamplingBit |
                        RenderingDevice.TextureUsageBits.CanCopyFromBit
        };
        _rdMacroHeightArray = _hiZRd.TextureCreate(heightArrayFmt, new RDTextureView());

        var hiZFmt = new RDTextureFormat
        {
            TextureType = RenderingDevice.TextureType.Type2DArray,
            Format = RenderingDevice.DataFormat.R32Sfloat,
            Width = HiZFaceSize,
            Height = HiZFaceSize,
            Depth = 1,
            ArrayLayers = 6,
            Mipmaps = HiZMipLevels,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit |
                        RenderingDevice.TextureUsageBits.StorageBit |
                        RenderingDevice.TextureUsageBits.CanCopyFromBit |
                        RenderingDevice.TextureUsageBits.CanCopyToBit
        };
        _rdHiZArray = _hiZRd.TextureCreate(hiZFmt, new RDTextureView());
        _rdHiZScratchArray = _hiZRd.TextureCreate(hiZFmt, new RDTextureView());

        for (int m = 0; m < HiZMipLevels; m++)
        {
            for (int f = 0; f < 6; f++)
            {
                _rdHiZMipLayerSlices[m, f] = _hiZRd.TextureCreateSharedFromSlice(
                    new RDTextureView(),
                    _rdHiZArray,
                    (uint)f,
                    (uint)m,
                    1,
                    RenderingDevice.TextureSliceType.Slice2D);
                _rdHiZScratchMipSlices[m, f] = _hiZRd.TextureCreateSharedFromSlice(
                    new RDTextureView(),
                    _rdHiZScratchArray,
                    (uint)f,
                    (uint)m,
                    1,
                    RenderingDevice.TextureSliceType.Slice2D);
            }
        }

        _rdHiZSampler = _hiZRd.SamplerCreate(new RDSamplerState
        {
            MinFilter = RenderingDevice.SamplerFilter.Nearest,
            MagFilter = RenderingDevice.SamplerFilter.Nearest,
            MipFilter = RenderingDevice.SamplerFilter.Nearest,
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge,
            RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
            RepeatW = RenderingDevice.SamplerRepeatMode.ClampToEdge
        });

        _rdBakeShader = CompileComputeShader(_hiZRd, BakeMacroAndHiZGlsl);
        _rdBakePipeline = _hiZRd.ComputePipelineCreate(_rdBakeShader);
        _rdDownsampleShader = CompileComputeShader(_hiZRd, DownsampleHiZGlsl);
        _rdDownsamplePipeline = _hiZRd.ComputePipelineCreate(_rdDownsampleShader);
        _rdPrepShader = CompileComputeShader(_hiZRd, HiZPrepareIndirectGlsl);
        _rdPrepPipeline = _hiZRd.ComputePipelineCreate(_rdPrepShader);
        _rdCullShader = CompileComputeShader(_hiZRd, HiZIndirectCullGlsl);
        _rdCullPipeline = _hiZRd.ComputePipelineCreate(_rdCullShader);

        _bufHiZParams = _hiZRd.UniformBufferCreate((uint)_hiZParamsBytes.Length, _hiZParamsBytes);
        _bufHiZCandidates = _hiZRd.StorageBufferCreate((uint)_hiZCandidatesBytes.Length, _hiZCandidatesBytes);
        _bufHiZActiveIndices = _hiZRd.StorageBufferCreate((uint)(HiZMaxCandidates * 4));
        _bufHiZIndirectArgs = _hiZRd.StorageBufferCreate(16, _hiZIndirectResetBytes, RenderingDevice.StorageBufferUsage.Indirect);
        _bufHiZVisibility = _hiZRd.StorageBufferCreate((uint)_hiZVisibilityBytes.Length);

        for (int f = 0; f < 6; f++)
        {
            var bakeUniforms = new global::Godot.Collections.Array<RDUniform>
            {
                MakeRdTextureUniform(0, RenderingDevice.UniformType.SamplerWithTexture, _rdHiZSampler, _rdMacroSrcArray),
                MakeRdImageUniform(1, _rdMacroAlbedoArray),
                MakeRdImageUniform(2, _rdMacroNormalArray),
                MakeRdImageUniform(3, _rdHiZMipLayerSlices[0, f]),
                MakeRdImageUniform(4, _rdMacroHeightArray)
            };
            _rdBakeUniformSets[f] = _hiZRd.UniformSetCreate(bakeUniforms, _rdBakeShader, 0);

            for (int m = 1; m < HiZMipLevels; m++)
            {
                var dsUniforms = new global::Godot.Collections.Array<RDUniform>
                {
                    MakeRdTextureUniform(0, RenderingDevice.UniformType.SamplerWithTexture, _rdHiZSampler, _rdHiZArray),
                    MakeRdImageUniform(1, _rdHiZScratchMipSlices[m, f])
                };
                _rdDownsampleUniformSets[m, f] = _hiZRd.UniformSetCreate(dsUniforms, _rdDownsampleShader, 0);
            }
        }

        var prepUniforms = new global::Godot.Collections.Array<RDUniform>
        {
            MakeRdBufferUniform(0, RenderingDevice.UniformType.UniformBuffer, _bufHiZParams),
            MakeRdBufferUniform(1, RenderingDevice.UniformType.StorageBuffer, _bufHiZCandidates),
            MakeRdBufferUniform(2, RenderingDevice.UniformType.StorageBuffer, _bufHiZActiveIndices),
            MakeRdBufferUniform(3, RenderingDevice.UniformType.StorageBuffer, _bufHiZIndirectArgs),
            MakeRdBufferUniform(4, RenderingDevice.UniformType.StorageBuffer, _bufHiZVisibility)
        };
        _rdPrepUniformSet = _hiZRd.UniformSetCreate(prepUniforms, _rdPrepShader, 0);

        var cullUniforms = new global::Godot.Collections.Array<RDUniform>
        {
            MakeRdBufferUniform(0, RenderingDevice.UniformType.UniformBuffer, _bufHiZParams),
            MakeRdBufferUniform(1, RenderingDevice.UniformType.StorageBuffer, _bufHiZCandidates),
            MakeRdBufferUniform(2, RenderingDevice.UniformType.StorageBuffer, _bufHiZActiveIndices),
            MakeRdBufferUniform(3, RenderingDevice.UniformType.StorageBuffer, _bufHiZVisibility),
            MakeRdTextureUniform(4, RenderingDevice.UniformType.SamplerWithTexture, _rdHiZSampler, _rdHiZArray),
            MakeRdBufferUniform(5, RenderingDevice.UniformType.StorageBuffer, _bufHiZIndirectArgs)
        };
        _rdCullUniformSet = _hiZRd.UniformSetCreate(cullUniforms, _rdCullShader, 0);

        DispatchBakeAndHiZPyramid();
        UploadBakedArraysFromGpu();
        _radialHiZGpuActive = true;
        GD.Print($"[RadialComputeHiZ] RenderingDevice + 6-layer RDTexture2DArray ({HiZFaceSize}x{HiZFaceSize}x6, {HiZMipLevels} mips) Concave Hi-Z Indirect Compute ONLINE.");
    }

    private void DispatchBakeAndHiZPyramid()
    {
        if (_hiZRd == null) return;
        byte[] push = _hiZPushConstScratch;
        Span<uint> pu = MemoryMarshal.Cast<byte, uint>(push.AsSpan());
        Span<float> pf = MemoryMarshal.Cast<byte, float>(push.AsSpan());

        long cl = _hiZRd.ComputeListBegin();
        _hiZRd.ComputeListBindComputePipeline(cl, _rdBakePipeline);
        uint groups0 = (uint)(HiZFaceSize / 8);
        float rockStartH = MathF.Max(26.0f, _radialHollowConfig.ReliefAmplitude * 0.55f);
        float snowStartH = MathF.Max(48.0f, _radialHollowConfig.ReliefAmplitude * 0.88f);
        for (int f = 0; f < 6; f++)
        {
            pu[0] = (uint)f;
            pu[1] = HiZFaceSize;
            pf[2] = _radialHollowConfig.InnerRadius;
            pf[3] = _radialHollowConfig.InnerRadius + 0.35f;
            pf[4] = rockStartH;
            pf[5] = snowStartH;
            pf[6] = 0.0f;
            pf[7] = 0.0f;
            _hiZRd.ComputeListBindUniformSet(cl, _rdBakeUniformSets[f], 0);
            _hiZRd.ComputeListSetPushConstant(cl, push, 32);
            _hiZRd.ComputeListDispatch(cl, groups0, groups0, 1);
        }

        _hiZRd.ComputeListEnd();

        int srcDim = HiZFaceSize;
        for (int m = 1; m < HiZMipLevels; m++)
        {
            long mipCl = _hiZRd.ComputeListBegin();
            int dstDim = Math.Max(1, srcDim >> 1);
            uint g = (uint)Math.Max(1, (dstDim + 7) / 8);
            _hiZRd.ComputeListBindComputePipeline(mipCl, _rdDownsamplePipeline);
            for (int f = 0; f < 6; f++)
            {
                pu[0] = (uint)f;
                pu[1] = (uint)dstDim;
                pu[2] = (uint)(m - 1);
                pu[3] = (uint)srcDim;
                _hiZRd.ComputeListBindUniformSet(mipCl, _rdDownsampleUniformSets[m, f], 0);
                _hiZRd.ComputeListSetPushConstant(mipCl, push, 16);
                _hiZRd.ComputeListDispatch(mipCl, g, g, 1);
            }
            _hiZRd.ComputeListEnd();
            for (int f = 0; f < 6; f++)
            {
                _hiZRd.TextureCopy(
                    _rdHiZScratchArray,
                    _rdHiZArray,
                    GVector3.Zero,
                    GVector3.Zero,
                    new GVector3(dstDim, dstDim, 1),
                    (uint)m,
                    (uint)m,
                    (uint)f,
                    (uint)f);
            }
            srcDim = dstDim;
        }
        _hiZRd.Submit();
        _hiZRd.Sync();
    }

    private void UploadBakedArraysFromGpu()
    {
        if (_hiZRd == null) return;
        var albedoImgs = new global::Godot.Collections.Array<Image>();
        var normalImgs = new global::Godot.Collections.Array<Image>();
        var heightImgs = new global::Godot.Collections.Array<Image>();
        for (int f = 0; f < 6; f++)
        {
            byte[] aBytes = _hiZRd.TextureGetData(_rdMacroAlbedoArray, (uint)f);
            byte[] nBytes = _hiZRd.TextureGetData(_rdMacroNormalArray, (uint)f);
            byte[] hBytes = _hiZRd.TextureGetData(_rdMacroHeightArray, (uint)f);
            albedoImgs.Add(Image.CreateFromData(HiZFaceSize, HiZFaceSize, false, Image.Format.Rgba8, aBytes));
            normalImgs.Add(Image.CreateFromData(HiZFaceSize, HiZFaceSize, false, Image.Format.Rgba8, nBytes));
            heightImgs.Add(Image.CreateFromData(HiZFaceSize, HiZFaceSize, false, Image.Format.Rf, hBytes));
        }
        var albedoArr = new Texture2DArray();
        albedoArr.CreateFromImages(albedoImgs);
        var normalArr = new Texture2DArray();
        normalArr.CreateFromImages(normalImgs);
        var heightArr = new Texture2DArray();
        heightArr.CreateFromImages(heightImgs);
        _radialBakedMacroAlbedoTexArray = albedoArr;
        _radialBakedMacroNormalTexArray = normalArr;
        _radialBakedMacroHeightTexArray = heightArr;
    }

    private void BakeCpuMacroNormalAlbedoArrays(float[] unusedScratch, global::Godot.Collections.Array<byte[]> srcLayers)
    {
        var albedoImgs = new global::Godot.Collections.Array<Image>();
        var normalImgs = new global::Godot.Collections.Array<Image>();
        var heightImgs = new global::Godot.Collections.Array<Image>();
        byte[] aBytes = _hiZBakeImgBytesA;
        byte[] nBytes = _hiZBakeImgBytesN;
        byte[] hBytes = _hiZBakeImgBytesH;
        Span<float> hFloats = MemoryMarshal.Cast<byte, float>(hBytes.AsSpan());
        float waterTableR = _radialHollowConfig.InnerRadius + 0.35f;
        float invSpan = 2.0f / (HiZFaceSize - 1);

        for (int f = 0; f < 6; f++)
        {
            ReadOnlySpan<float> layer = MemoryMarshal.Cast<byte, float>(srcLayers[f].AsSpan());
            SVector3 fn = s_farLodFaceNormals[f], fu = s_farLodFaceU[f], fv = s_farLodFaceV[f];

            for (int y = 0; y < HiZFaceSize; y++)
            {
                float tv = (y * invSpan) - 1.0f;
                float stepV = (y == 0 || y == HiZFaceSize - 1) ? 0.5f : 1.0f;
                for (int x = 0; x < HiZFaceSize; x++)
                {
                    float tu = (x * invSpan) - 1.0f;
                    float stepU = (x == 0 || x == HiZFaceSize - 1) ? 0.5f : 1.0f;
                    int idx = (y * HiZFaceSize) + x;
                    int f4 = idx * 4;
                    float localR = layer[f4 + 0];
                    HollowBiomeKind biome = (HollowBiomeKind)(int)MathF.Round(layer[f4 + 1]);
                    float moist = layer[f4 + 2];
                    float inwardH = layer[f4 + 3];

                    int xL = Math.Max(0, x - 1), xR = Math.Min(HiZFaceSize - 1, x + 1);
                    int yD = Math.Max(0, y - 1), yU = Math.Min(HiZFaceSize - 1, y + 1);
                    float rL = layer[((y * HiZFaceSize) + xL) * 4];
                    float rR = layer[((y * HiZFaceSize) + xR) * 4];
                    float rD = layer[((yD * HiZFaceSize) + x) * 4];
                    float rU = layer[((yU * HiZFaceSize) + x) * 4];

                    SVector3 dir = SVector3.Normalize(fn + (fu * tu) + (fv * tv));
                    float baseStepM = (4.0f / (HiZFaceSize - 1)) * MathF.Max(64.0f, localR);
                    SVector3 nInward = SVector3.Normalize((-dir) + fu * ((rR - rL) / (baseStepM * stepU)) + fv * ((rU - rD) / (baseStepM * stepV)));
                    float slope = 1.0f - Math.Clamp(SVector3.Dot(nInward, -dir), 0.0f, 1.0f);
                    SVector3 rgb = EvaluateFarLodSurfaceColor(
                        biome, localR, waterTableR, inwardH,
                        MathF.Max(26.0f, _radialHollowConfig.ReliefAmplitude * 0.55f),
                        MathF.Max(48.0f, _radialHollowConfig.ReliefAmplitude * 0.88f),
                        moist, slope);

                    hFloats[idx] = localR;

                    int b4 = idx * 4;
                    aBytes[b4 + 0] = (byte)Math.Clamp((int)(rgb.X * 255.0f), 0, 255);
                    aBytes[b4 + 1] = (byte)Math.Clamp((int)(rgb.Y * 255.0f), 0, 255);
                    aBytes[b4 + 2] = (byte)Math.Clamp((int)(rgb.Z * 255.0f), 0, 255);
                    aBytes[b4 + 3] = localR > waterTableR ? (byte)255 : (byte)0;

                    nBytes[b4 + 0] = (byte)Math.Clamp((int)((nInward.X * 0.5f + 0.5f) * 255.0f), 0, 255);
                    nBytes[b4 + 1] = (byte)Math.Clamp((int)((nInward.Y * 0.5f + 0.5f) * 255.0f), 0, 255);
                    nBytes[b4 + 2] = (byte)Math.Clamp((int)((nInward.Z * 0.5f + 0.5f) * 255.0f), 0, 255);
                    nBytes[b4 + 3] = (byte)Math.Clamp((int)(slope * 255.0f), 0, 255);
                }
            }
            albedoImgs.Add(Image.CreateFromData(HiZFaceSize, HiZFaceSize, false, Image.Format.Rgba8, aBytes));
            normalImgs.Add(Image.CreateFromData(HiZFaceSize, HiZFaceSize, false, Image.Format.Rgba8, nBytes));
            heightImgs.Add(Image.CreateFromData(HiZFaceSize, HiZFaceSize, false, Image.Format.Rf, hBytes));
        }

        var albedoArr = new Texture2DArray();
        albedoArr.CreateFromImages(albedoImgs);
        var normalArr = new Texture2DArray();
        normalArr.CreateFromImages(normalImgs);
        var heightArr = new Texture2DArray();
        heightArr.CreateFromImages(heightImgs);
        _radialBakedMacroAlbedoTexArray = albedoArr;
        _radialBakedMacroNormalTexArray = normalArr;
        _radialBakedMacroHeightTexArray = heightArr;
    }

    private void ApplyBakedMacroTexturesToFarShellMaterial()
    {
        if (_radialBakedMacroAlbedoTexArray == null || _radialBakedMacroNormalTexArray == null) return;
        if (_radialFarShellMaterial != null && IsInstanceValid(_radialFarShellMaterial))
        {
            _radialFarShellMaterial.SetShaderParameter(UniformMacroAlbedoArray, _radialBakedMacroAlbedoTexArray);
            _radialFarShellMaterial.SetShaderParameter(UniformMacroNormalArray, _radialBakedMacroNormalTexArray);
            _radialFarShellMaterial.SetShaderParameter(UniformHasBakedMacroArrays, 1.0f);
        }
        if (_farLodMaterial != null && IsInstanceValid(_farLodMaterial) && _radialBakedMacroHeightTexArray != null)
        {
            _farLodMaterial.SetShaderParameter(UniformMacroAlbedoArray, _radialBakedMacroAlbedoTexArray);
            _farLodMaterial.SetShaderParameter(UniformMacroNormalArray, _radialBakedMacroNormalTexArray);
            _farLodMaterial.SetShaderParameter(UniformMacroHeightArray, _radialBakedMacroHeightTexArray);
            _farLodMaterial.SetShaderParameter(UniformMacroFaceSize, (float)HiZFaceSize);
            _farLodMaterial.SetShaderParameter(UniformHasBakedMacroArrays, 1.0f);
        }
    }

    private void UpdateRadialConcaveHiZCulling(SVector3 camPos, SVector3 camFwd, int nodeCount)
    {
        EnsureRadialComputeHiZInitialized();
        int clampedCount = Math.Clamp(nodeCount, 0, HiZMaxCandidates);
        if (clampedCount == 0) return;

        bool moved = !float.IsFinite(_lastHiZCullCamPos.X) ||
            SVector3.DistanceSquared(camPos, _lastHiZCullCamPos) >= 16.0f ||
            SVector3.Dot(camFwd, _lastHiZCullCamFwd) < 0.996f ||
            clampedCount != _lastHiZCullNodeCount;
        if (!moved) return;

        _lastHiZCullCamPos = camPos;
        _lastHiZCullCamFwd = camFwd;
        _lastHiZCullNodeCount = clampedCount;

        // Per-frame culling uses the pre-baked CPU Concave Hi-Z mip pyramid (<0.1ms, 0B alloc)
        // to avoid synchronous _hiZRd.Submit()/_hiZRd.Sync()/BufferGetData() GPU stalls on the main thread.
        EvaluateCpuConcaveHiZCulling(camPos, clampedCount);
    }

    private void DispatchGpuConcaveHiZIndirectCull(SVector3 camPos, int nodeCount)
    {
        if (_hiZRd == null) return;

        for (int i = 0; i < nodeCount; i++)
        {
            ref readonly FarLodNode n = ref _farLodNodes[i];
            int b = i * 8;
            _hiZCandidatesFloats[b + 0] = n.Center.X;
            _hiZCandidatesFloats[b + 1] = n.Center.Y;
            _hiZCandidatesFloats[b + 2] = n.Center.Z;
            _hiZCandidatesFloats[b + 3] = n.BoundingRadius;
            _hiZCandidatesFloats[b + 4] = n.Face;
            _hiZCandidatesFloats[b + 5] = n.Level;
            _hiZCandidatesFloats[b + 6] = 0.0f;
            _hiZCandidatesFloats[b + 7] = 0.0f;
        }
        int candBytes = nodeCount * 32;
        Buffer.BlockCopy(_hiZCandidatesFloats, 0, _hiZCandidatesBytes, 0, candBytes);
        _hiZRd.BufferUpdate(_bufHiZCandidates, 0, (uint)candBytes, _hiZCandidatesBytes);

        Span<float> pf = MemoryMarshal.Cast<byte, float>(_hiZParamsBytes.AsSpan());
        Span<uint> pu = MemoryMarshal.Cast<byte, uint>(_hiZParamsBytes.AsSpan());
        pf[0] = camPos.X; pf[1] = camPos.Y; pf[2] = camPos.Z; pf[3] = _radialHollowConfig.InnerRadius;
        pf[4] = _radialHollowConfig.SphereCenter.X;
        pf[5] = _radialHollowConfig.SphereCenter.Y;
        pf[6] = _radialHollowConfig.SphereCenter.Z;
        pf[7] = MathF.Max(14.0f, _radialHollowConfig.ReliefAmplitude * 0.22f);
        pu[8] = (uint)nodeCount;
        pu[9] = HiZFaceSize;
        pu[10] = HiZMipLevels;
        pu[11] = 0;
        _hiZRd.BufferUpdate(_bufHiZParams, 0, (uint)_hiZParamsBytes.Length, _hiZParamsBytes);

        Span<uint> resetArgs = MemoryMarshal.Cast<byte, uint>(_hiZIndirectResetBytes.AsSpan());
        resetArgs[0] = 0; resetArgs[1] = 1; resetArgs[2] = 1; resetArgs[3] = 0;
        _hiZRd.BufferUpdate(_bufHiZIndirectArgs, 0, 16, _hiZIndirectResetBytes);

        long cl = _hiZRd.ComputeListBegin();
        _hiZRd.ComputeListBindComputePipeline(cl, _rdPrepPipeline);
        _hiZRd.ComputeListBindUniformSet(cl, _rdPrepUniformSet, 0);
        uint prepGroups = (uint)((nodeCount + 63) / 64);
        _hiZRd.ComputeListDispatch(cl, prepGroups, 1, 1);

        _hiZRd.ComputeListAddBarrier(cl);
        _hiZRd.ComputeListBindComputePipeline(cl, _rdCullPipeline);
        _hiZRd.ComputeListBindUniformSet(cl, _rdCullUniformSet, 0);
        _hiZRd.ComputeListDispatchIndirect(cl, _bufHiZIndirectArgs, 0);
        _hiZRd.ComputeListEnd();

        _hiZRd.Submit();
        _hiZRd.Sync();

        byte[] visBytes = _hiZRd.BufferGetData(_bufHiZVisibility, 0, (uint)(nodeCount * 4));
        ReadOnlySpan<uint> visUints = MemoryMarshal.Cast<byte, uint>(visBytes.AsSpan());
        for (int i = 0; i < nodeCount && i < visUints.Length; i++)
        {
            _farLodHiZVisible[i] = visUints[i] != 0;
        }
    }

    private void EvaluateCpuConcaveHiZCulling(SVector3 camPos, int nodeCount)
    {
        SVector3 center = _radialHollowConfig.SphereCenter;
        float margin = MathF.Max(14.0f, _radialHollowConfig.ReliefAmplitude * 0.22f);

        for (int i = 0; i < nodeCount; i++)
        {
            ref readonly FarLodNode node = ref _farLodNodes[i];
            SVector3 toNode = node.Center - camPos;
            float distSq = toNode.LengthSquared();
            if (distSq < (160.0f * 160.0f) || node.Level <= 1)
            {
                _farLodHiZVisible[i] = true;
                continue;
            }

            bool occluded = true;
            const int steps = 10;
            for (int s = 1; s <= steps; s++)
            {
                float t = 0.10f + (0.78f * s / (steps + 1));
                SVector3 p = camPos + (toNode * t);
                SVector3 off = p - center;
                float rRay = off.Length();
                if (rRay < 1e-4f) { occluded = false; break; }

                float rMinRidge = SampleCpuHiZMinRadius(off / rRay, mip: 0);
                if (rRay <= rMinRidge + node.BoundingRadius + margin)
                {
                    occluded = false;
                    break;
                }
            }
            _farLodHiZVisible[i] = !occluded;
        }
    }

    private float SampleCpuHiZMinRadius(SVector3 dir, int mip)
    {
        int clampedMip = Math.Clamp(mip, 0, HiZMipLevels - 1);
        int dim = Math.Max(1, HiZFaceSize >> clampedMip);
        float ax = MathF.Abs(dir.X), ay = MathF.Abs(dir.Y), az = MathF.Abs(dir.Z);
        int face;
        float u, v;
        if (ax >= ay && ax >= az)
        {
            face = dir.X >= 0.0f ? 0 : 1;
            u = (dir.X >= 0.0f ? dir.Z : -dir.Z) / ax;
            v = dir.Y / ax;
        }
        else if (ay >= ax && ay >= az)
        {
            face = dir.Y >= 0.0f ? 2 : 3;
            u = dir.X / ay;
            v = (dir.Y >= 0.0f ? dir.Z : -dir.Z) / ay;
        }
        else
        {
            face = dir.Z >= 0.0f ? 4 : 5;
            u = (dir.Z >= 0.0f ? -dir.X : dir.X) / az;
            v = dir.Y / az;
        }

        int ix = dim > 1 ? Math.Clamp((int)MathF.Round((u * 0.5f + 0.5f) * (dim - 1)), 0, dim - 1) : 0;
        int iy = dim > 1 ? Math.Clamp((int)MathF.Round((v * 0.5f + 0.5f) * (dim - 1)), 0, dim - 1) : 0;
        return _cpuHiZMips[clampedMip][(face * dim * dim) + (iy * dim) + ix];
    }

    private bool IsFarLodNodeOccludedByConcaveHiZ(int nodeIdx)
    {
        if (!_radialHiZInitialized || (uint)nodeIdx >= (uint)HiZMaxCandidates) return false;
        return !_farLodHiZVisible[nodeIdx];
    }

    /// <summary>
    /// Lossless conservative hollow-sphere horizon-curvature &amp; ridge occlusion test using the precomputed
    /// CPU Concave Hi-Z mip pyramid (0B steady-state GC). Returns true ONLY when the entire sight-ray passes
    /// behind closer terrain ridges/horizon curvature.
    /// </summary>
    private bool IsSphereOccludedByConcaveHiZ(SVector3 camPos, SVector3 targetCenter, float boundingRadius)
    {
        if (!_radialHiZInitialized) return false;

        SVector3 toTarget = targetCenter - camPos;
        float distSq = toTarget.LengthSquared();
        float minCheck = 160.0f + boundingRadius;
        if (distSq <= minCheck * minCheck) return false;

        SVector3 center = _radialHollowConfig.SphereCenter;
        float margin = MathF.Max(14.0f, _radialHollowConfig.ReliefAmplitude * 0.22f) + boundingRadius;
        const int steps = 8;
        for (int s = 1; s <= steps; s++)
        {
            float t = 0.12f + (0.76f * s / (steps + 1));
            SVector3 p = camPos + (toTarget * t);
            SVector3 off = p - center;
            float rRay = off.Length();
            if (rRay < 1e-4f) return false;

            float rMinRidge = SampleCpuHiZMinRadius(off / rRay, mip: 0);
            if (rRay <= rMinRidge + margin)
            {
                return false;
            }
        }
        return true;
    }

    private static Rid CompileComputeShader(RenderingDevice rd, string glsl)
    {
        using var src = new RDShaderSource { SourceCompute = glsl };
        using var spirv = rd.ShaderCompileSpirVFromSource(src);
        string err = spirv.CompileErrorCompute;
        if (!string.IsNullOrEmpty(err))
        {
            throw new InvalidOperationException($"RadialComputeHiZ GLSL compile error: {err}");
        }
        return rd.ShaderCreateFromSpirV(spirv);
    }

    private static RDUniform MakeRdTextureUniform(int binding, RenderingDevice.UniformType type, Rid sampler, Rid tex)
    {
        var u = new RDUniform { UniformType = type, Binding = binding };
        u.AddId(sampler);
        u.AddId(tex);
        return u;
    }

    private static RDUniform MakeRdImageUniform(int binding, Rid imageSlice)
    {
        var u = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = binding };
        u.AddId(imageSlice);
        return u;
    }

    private static RDUniform MakeRdBufferUniform(int binding, RenderingDevice.UniformType type, Rid buffer)
    {
        var u = new RDUniform { UniformType = type, Binding = binding };
        u.AddId(buffer);
        return u;
    }

    private void DisposeRadialComputeHiZAndChunkPool()
    {
        if (OS.GetThreadCallerId() != OS.GetMainThreadId())
        {
            Callable.From(DisposeRadialComputeHiZAndChunkPool).CallDeferred();
            return;
        }
        DisposeRadialChunkNodesAndRids();
        DisposeRadialComputeHiZResources();
        _radialChunkGenPool?.Dispose();
        _radialChunkGenPool = null;
    }

    private void DisposeRadialComputeHiZResources()
    {
        if (_hiZRd != null)
        {
            if (_rdPrepUniformSet.IsValid) _hiZRd.FreeRid(_rdPrepUniformSet);
            if (_rdCullUniformSet.IsValid) _hiZRd.FreeRid(_rdCullUniformSet);
            for (int f = 0; f < 6; f++)
            {
                if (_rdBakeUniformSets[f].IsValid) _hiZRd.FreeRid(_rdBakeUniformSets[f]);
                _rdBakeUniformSets[f] = default;
                for (int m = 0; m < HiZMipLevels; m++)
                {
                    if (_rdDownsampleUniformSets[m, f].IsValid) _hiZRd.FreeRid(_rdDownsampleUniformSets[m, f]);
                    _rdDownsampleUniformSets[m, f] = default;
                    if (_rdHiZMipLayerSlices[m, f].IsValid) _hiZRd.FreeRid(_rdHiZMipLayerSlices[m, f]);
                    _rdHiZMipLayerSlices[m, f] = default;
                    if (_rdHiZScratchMipSlices[m, f].IsValid) _hiZRd.FreeRid(_rdHiZScratchMipSlices[m, f]);
                    _rdHiZScratchMipSlices[m, f] = default;
                }
            }
            if (_rdBakePipeline.IsValid) _hiZRd.FreeRid(_rdBakePipeline);
            if (_rdBakeShader.IsValid) _hiZRd.FreeRid(_rdBakeShader);
            if (_rdDownsamplePipeline.IsValid) _hiZRd.FreeRid(_rdDownsamplePipeline);
            if (_rdDownsampleShader.IsValid) _hiZRd.FreeRid(_rdDownsampleShader);
            if (_rdPrepPipeline.IsValid) _hiZRd.FreeRid(_rdPrepPipeline);
            if (_rdPrepShader.IsValid) _hiZRd.FreeRid(_rdPrepShader);
            if (_rdCullPipeline.IsValid) _hiZRd.FreeRid(_rdCullPipeline);
            if (_rdCullShader.IsValid) _hiZRd.FreeRid(_rdCullShader);
            if (_rdHiZSampler.IsValid) _hiZRd.FreeRid(_rdHiZSampler);
            if (_rdMacroSrcArray.IsValid) _hiZRd.FreeRid(_rdMacroSrcArray);
            if (_rdMacroAlbedoArray.IsValid) _hiZRd.FreeRid(_rdMacroAlbedoArray);
            if (_rdMacroNormalArray.IsValid) _hiZRd.FreeRid(_rdMacroNormalArray);
            if (_rdMacroHeightArray.IsValid) _hiZRd.FreeRid(_rdMacroHeightArray);
            if (_rdHiZArray.IsValid) _hiZRd.FreeRid(_rdHiZArray);
            if (_rdHiZScratchArray.IsValid) _hiZRd.FreeRid(_rdHiZScratchArray);
            if (_bufHiZParams.IsValid) _hiZRd.FreeRid(_bufHiZParams);
            if (_bufHiZCandidates.IsValid) _hiZRd.FreeRid(_bufHiZCandidates);
            if (_bufHiZActiveIndices.IsValid) _hiZRd.FreeRid(_bufHiZActiveIndices);
            if (_bufHiZIndirectArgs.IsValid) _hiZRd.FreeRid(_bufHiZIndirectArgs);
            if (_bufHiZVisibility.IsValid) _hiZRd.FreeRid(_bufHiZVisibility);
            _hiZRd.Free();
            _hiZRd = null;
        }
        _rdPrepUniformSet = default;
        _rdCullUniformSet = default;
        _rdBakePipeline = default; _rdBakeShader = default;
        _rdDownsamplePipeline = default; _rdDownsampleShader = default;
        _rdPrepPipeline = default; _rdPrepShader = default;
        _rdCullPipeline = default; _rdCullShader = default;
        _rdHiZSampler = default;
        _rdMacroSrcArray = default;
        _rdMacroAlbedoArray = default;
        _rdMacroNormalArray = default;
        _rdMacroHeightArray = default;
        _rdHiZArray = default;
        _rdHiZScratchArray = default;
        _bufHiZParams = default;
        _bufHiZCandidates = default;
        _bufHiZActiveIndices = default;
        _bufHiZIndirectArgs = default;
        _bufHiZVisibility = default;
        _radialBakedMacroAlbedoTexArray = null;
        _radialBakedMacroNormalTexArray = null;
        _radialBakedMacroHeightTexArray = null;
        _radialHiZGpuActive = false;
        _radialHiZInitialized = false;
    }

    private const string BakeMacroAndHiZGlsl = """
        #version 450
        layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

        layout(set = 0, binding = 0) uniform sampler2DArray u_src_macro;
        layout(set = 0, binding = 1, rgba8) uniform writeonly image2DArray u_out_albedo;
        layout(set = 0, binding = 2, rgba8) uniform writeonly image2DArray u_out_normal;
        layout(set = 0, binding = 3, r32f) uniform writeonly image2D u_out_hiz_mip0;
        layout(set = 0, binding = 4, r32f) uniform writeonly image2DArray u_out_height;

        layout(push_constant, std430) uniform Push {
            uint face;
            uint faceSize;
            float innerRadius;
            float waterTableR;
            float rockStartH;
            float snowStartH;
            float pad0;
            float pad1;
        } u_pc;

        vec3 face_dir(uint f, float u, float v) {
            if (f == 0u) return normalize(vec3( 1.0, v,  u));
            if (f == 1u) return normalize(vec3(-1.0, v, -u));
            if (f == 2u) return normalize(vec3( u,  1.0,  v));
            if (f == 3u) return normalize(vec3( u, -1.0, -v));
            if (f == 4u) return normalize(vec3(-u,  v,  1.0));
            return normalize(vec3( u,  v, -1.0));
        }

        void face_axes(uint f, out vec3 fu, out vec3 fv) {
            if (f == 0u)      { fu = vec3( 0, 0, 1); fv = vec3(0, 1,  0); }
            else if (f == 1u) { fu = vec3( 0, 0,-1); fv = vec3(0, 1,  0); }
            else if (f == 2u) { fu = vec3( 1, 0, 0); fv = vec3(0, 0,  1); }
            else if (f == 3u) { fu = vec3( 1, 0, 0); fv = vec3(0, 0, -1); }
            else if (f == 4u) { fu = vec3(-1, 0, 0); fv = vec3(0, 1,  0); }
            else              { fu = vec3( 1, 0, 0); fv = vec3(0, 1,  0); }
        }

        void main() {
            int ix = int(gl_GlobalInvocationID.x);
            int iy = int(gl_GlobalInvocationID.y);
            int N = int(u_pc.faceSize);
            if (ix >= N || iy >= N) return;

            int f = int(u_pc.face);
            vec4 c = texelFetch(u_src_macro, ivec3(ix, iy, f), 0);
            float localR = c.x;
            int biome = int(round(c.y));
            float moist = c.z;
            float inwardH = c.w;

            float rL = texelFetch(u_src_macro, ivec3(max(0, ix - 1), iy, f), 0).x;
            float rR = texelFetch(u_src_macro, ivec3(min(N - 1, ix + 1), iy, f), 0).x;
            float rD = texelFetch(u_src_macro, ivec3(ix, max(0, iy - 1), f), 0).x;
            float rU = texelFetch(u_src_macro, ivec3(ix, min(N - 1, iy + 1), f), 0).x;

            float invSpan = 2.0 / float(max(1, N - 1));
            float tu = (float(ix) * invSpan) - 1.0;
            float tv = (float(iy) * invSpan) - 1.0;
            vec3 dir = face_dir(u_pc.face, tu, tv);
            vec3 fu, fv;
            face_axes(u_pc.face, fu, fv);
            float baseStepM = (4.0 / float(max(1, N - 1))) * max(64.0, localR);
            float stepU = (ix == 0 || ix == N - 1) ? 0.5 : 1.0;
            float stepV = (iy == 0 || iy == N - 1) ? 0.5 : 1.0;
            vec3 nInward = normalize(-dir + fu * ((rR - rL) / (baseStepM * stepU)) + fv * ((rU - rD) / (baseStepM * stepV)));
            float slope = 1.0 - clamp(dot(nInward, -dir), 0.0, 1.0);

            vec3 rgb;
            float isWater = localR > u_pc.waterTableR ? 1.0 : 0.0;
            if (isWater > 0.5) {
                float subDepth = localR - u_pc.waterTableR;
                rgb = subDepth < 0.85
                    ? mix(vec3(0.62, 0.86, 0.88), vec3(0.10, 0.44, 0.52), clamp(subDepth / 0.85, 0.0, 1.0))
                    : mix(vec3(0.10, 0.44, 0.52), vec3(0.03, 0.14, 0.28), clamp((subDepth - 0.85) / 10.0, 0.0, 1.0));
            } else {
                if (biome == 0) rgb = mix(vec3(0.11, 0.34, 0.14), vec3(0.22, 0.48, 0.18), moist);
                else if (biome == 1) rgb = mix(vec3(0.16, 0.28, 0.13), vec3(0.28, 0.24, 0.15), slope);
                else if (biome == 2) rgb = mix(vec3(0.84, 0.42, 0.18), vec3(0.68, 0.24, 0.10), slope);
                else if (biome == 3) rgb = mix(vec3(0.06, 0.06, 0.08), vec3(0.16, 0.10, 0.10), clamp(inwardH / 90.0, 0.0, 1.0));
                else if (biome == 4) rgb = mix(vec3(0.24, 0.12, 0.42), vec3(0.48, 0.20, 0.68), moist);
                else rgb = vec3(0.28, 0.30, 0.34);

                float aboveWater = u_pc.waterTableR - localR;
                if (aboveWater < 1.85 && slope < 0.65) {
                    float bankT = 1.0 - clamp(aboveWater / 1.85, 0.0, 1.0);
                    vec3 wetBank = (biome == 3)
                        ? vec3(0.08, 0.08, 0.10)
                        : ((biome == 2) ? vec3(0.46, 0.18, 0.08) : vec3(0.26, 0.24, 0.18));
                    rgb = mix(rgb, wetBank, bankT * 0.72);
                }
                if (inwardH > u_pc.rockStartH && biome != 3) {
                    float rockT = clamp((inwardH - u_pc.rockStartH) / 24.0, 0.0, 1.0);
                    vec3 rockTarget = (biome == 2) ? vec3(0.46, 0.24, 0.13) : vec3(0.26, 0.28, 0.31);
                    rgb = mix(rgb, rockTarget, rockT);
                }
                if (inwardH > u_pc.snowStartH && biome == 5 && slope < 0.55) {
                    rgb = mix(rgb, vec3(0.84, 0.89, 0.95), clamp((inwardH - u_pc.snowStartH) / 24.0, 0.0, 1.0));
                }
                if (slope > 0.38 && (inwardH <= u_pc.snowStartH || biome != 5)) {
                    vec3 steepTarget = (biome == 2) ? vec3(0.46, 0.24, 0.13) : vec3(0.22, 0.21, 0.20);
                    rgb = mix(rgb, steepTarget, clamp((slope - 0.38) * 1.6, 0.0, 0.85));
                }
            }

            imageStore(u_out_albedo, ivec3(ix, iy, f), vec4(clamp(rgb, 0.0, 1.0), isWater));
            imageStore(u_out_normal, ivec3(ix, iy, f), vec4(nInward * 0.5 + 0.5, slope));
            imageStore(u_out_hiz_mip0, ivec2(ix, iy), vec4(localR, 0.0, 0.0, 0.0));
            imageStore(u_out_height, ivec3(ix, iy, f), vec4(localR, 0.0, 0.0, 0.0));
        }
        """;

    private const string DownsampleHiZGlsl = """
        #version 450
        layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

        layout(set = 0, binding = 0) uniform sampler2DArray u_hiz_pyramid;
        layout(set = 0, binding = 1, r32f) uniform writeonly image2D u_out_mip;

        layout(push_constant, std430) uniform Push {
            uint face;
            uint dstSize;
            uint srcMip;
            uint srcSize;
        } u_pc;

        void main() {
            int ix = int(gl_GlobalInvocationID.x);
            int iy = int(gl_GlobalInvocationID.y);
            int dstN = int(u_pc.dstSize);
            if (ix >= dstN || iy >= dstN) return;

            int srcN = int(u_pc.srcSize);
            int sx = ix * 2;
            int sy = iy * 2;
            int f = int(u_pc.face);
            int m = int(u_pc.srcMip);

            float r00 = texelFetch(u_hiz_pyramid, ivec3(sx, sy, f), m).x;
            float r10 = texelFetch(u_hiz_pyramid, ivec3(min(srcN - 1, sx + 1), sy, f), m).x;
            float r01 = texelFetch(u_hiz_pyramid, ivec3(sx, min(srcN - 1, sy + 1), f), m).x;
            float r11 = texelFetch(u_hiz_pyramid, ivec3(min(srcN - 1, sx + 1), min(srcN - 1, sy + 1), f), m).x;
            imageStore(u_out_mip, ivec2(ix, iy), vec4(min(min(r00, r10), min(r01, r11)), 0.0, 0.0, 0.0));
        }
        """;

    private const string HiZPrepareIndirectGlsl = """
        #version 450
        layout(local_size_x = 64, local_size_y = 1, local_size_z = 1) in;

        struct Candidate {
            vec4 centerRadius;
            vec4 meta;
        };

        layout(set = 0, binding = 0, std140) uniform Params {
            vec4 camPosInnerR;
            vec4 sphereCenterMargin;
            uvec4 counts;
        } u_p;

        layout(set = 0, binding = 1, std430) readonly buffer Candidates {
            Candidate items[];
        } b_cand;

        layout(set = 0, binding = 2, std430) writeonly buffer ActiveIdx {
            uint indices[];
        } b_active;

        layout(set = 0, binding = 3, std430) buffer IndirectArgs {
            uint groupsX;
            uint groupsY;
            uint groupsZ;
            uint activeCount;
        } b_indirect;

        layout(set = 0, binding = 4, std430) writeonly buffer VisFlags {
            uint vis[];
        } b_vis;

        void main() {
            uint idx = gl_GlobalInvocationID.x;
            if (idx >= u_p.counts.x) return;

            Candidate c = b_cand.items[idx];
            vec3 d = c.centerRadius.xyz - u_p.camPosInnerR.xyz;
            float distSq = dot(d, d);
            if (distSq < (160.0 * 160.0) || c.meta.y <= 1.5) {
                b_vis.vis[idx] = 1u;
                return;
            }

            b_vis.vis[idx] = 1u;
            uint slot = atomicAdd(b_indirect.activeCount, 1u);
            b_active.indices[slot] = idx;
            uint neededGroups = (slot + 64u) / 64u;
            atomicMax(b_indirect.groupsX, neededGroups);
        }
        """;

    private const string HiZIndirectCullGlsl = """
        #version 450
        layout(local_size_x = 64, local_size_y = 1, local_size_z = 1) in;

        struct Candidate {
            vec4 centerRadius;
            vec4 meta;
        };

        layout(set = 0, binding = 0, std140) uniform Params {
            vec4 camPosInnerR;
            vec4 sphereCenterMargin;
            uvec4 counts;
        } u_p;

        layout(set = 0, binding = 1, std430) readonly buffer Candidates {
            Candidate items[];
        } b_cand;

        layout(set = 0, binding = 2, std430) readonly buffer ActiveIdx {
            uint indices[];
        } b_active;

        layout(set = 0, binding = 3, std430) writeonly buffer VisFlags {
            uint vis[];
        } b_vis;

        layout(set = 0, binding = 4) uniform sampler2DArray u_hiz;

        layout(set = 0, binding = 5, std430) readonly buffer IndirectArgs {
            uint groupsX;
            uint groupsY;
            uint groupsZ;
            uint activeCount;
        } b_indirect;

        float sample_hiz_min_r(vec3 dir, int mip) {
            vec3 ad = abs(dir);
            int face = 0;
            float u = 0.0, v = 0.0;
            if (ad.x >= ad.y && ad.x >= ad.z) {
                face = dir.x >= 0.0 ? 0 : 1;
                u = (dir.x >= 0.0 ? dir.z : -dir.z) / ad.x;
                v = dir.y / ad.x;
            } else if (ad.y >= ad.x && ad.y >= ad.z) {
                face = dir.y >= 0.0 ? 2 : 3;
                u = dir.x / ad.y;
                v = (dir.y >= 0.0 ? dir.z : -dir.z) / ad.y;
            } else {
                face = dir.z >= 0.0 ? 4 : 5;
                u = (dir.z >= 0.0 ? -dir.x : dir.x) / ad.z;
                v = dir.y / ad.z;
            }
            int dim = max(1, int(u_p.counts.y) >> mip);
            int ix = dim > 1 ? clamp(int(round((u * 0.5 + 0.5) * float(dim - 1))), 0, dim - 1) : 0;
            int iy = dim > 1 ? clamp(int(round((v * 0.5 + 0.5) * float(dim - 1))), 0, dim - 1) : 0;
            return texelFetch(u_hiz, ivec3(ix, iy, face), mip).x;
        }

        void main() {
            uint workIdx = gl_GlobalInvocationID.x;
            if (workIdx >= b_indirect.activeCount) return;

            uint candIdx = b_active.indices[workIdx];
            if (candIdx >= u_p.counts.x) return;

            Candidate c = b_cand.items[candIdx];
            vec3 camPos = u_p.camPosInnerR.xyz;
            vec3 center = u_p.sphereCenterMargin.xyz;
            float margin = u_p.sphereCenterMargin.w;
            vec3 toNode = c.centerRadius.xyz - camPos;
            float boundR = c.centerRadius.w;

            bool occluded = true;
            for (int s = 1; s <= 10; s++) {
                float t = 0.10 + (0.78 * float(s) / 11.0);
                vec3 p = camPos + toNode * t;
                vec3 off = p - center;
                float rRay = length(off);
                if (rRay < 0.0001) { occluded = false; break; }

                float rRidge = sample_hiz_min_r(off / rRay, 0);
                if (rRay <= rRidge + boundR + margin) {
                    occluded = false;
                    break;
                }
            }
            b_vis.vis[candIdx] = occluded ? 0u : 1u;
        }
        """;
}
