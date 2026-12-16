using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Chimera.Core.Physics;
using Godot;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Native Vulkan RenderingDevice GPU Compute driver for UnifiedFluidVfxFieldEngine (256 x 256 at 0.125m/texel).
/// Uses a local RenderingDevice + GLSL 450 compute shader (`unified_fluid_vfx_compute.glsl`) with pre-allocated
/// ping-pong storage buffers and dual cached uniform sets (zero per-frame pipeline or descriptor allocation).
/// Falls back cleanly to CPU `UnifiedFluidVfxFieldEngine` ONLY when running headless (`DisplayServer == "headless"`).
/// </summary>
public sealed class GpuFluidVfxComputeRunner : IDisposable
{
    public const int GpuGridSize = 256;
    public const float GpuCellSpacingMeters = 0.125f; // 256 * 0.125 = 32.0m x 32.0m domain at high detail
    private const int CellFloatCount = 16;            // 4x vec4 = 64 bytes per cell
    private const int MaxImpulses = PhysicalSpellEngine.MaxEmittedImpulsesPerTick; // 32

    private readonly UnifiedFluidVfxFieldEngine _cpuFallback = new(64, 0.5f);
    private readonly byte[] _fieldRgba;
    private readonly byte[] _thermalRgba;
    private readonly byte[] _cpuFieldRgba = new byte[64 * 64 * 4];
    private readonly byte[] _cpuThermalRgba = new byte[64 * 64 * 4];
    private readonly float[] _initCellFloats;
    private readonly float[] _impulseStaging = new float[MaxImpulses * 8];
    private readonly float[] _paramFloats = new float[12];
    private readonly byte[] _paramBytes = new byte[48];
    private readonly byte[] _impulseBytes = new byte[MaxImpulses * 32];
    private readonly byte[] _initCellBytes;

    private RenderingDevice? _rd;
    private Rid _shaderRid;
    private Rid _pipelineRid;
    private Rid _bufCellsA;
    private Rid _bufCellsB;
    private Rid _bufImpulses;
    private Rid _bufOutField;
    private Rid _bufOutThermal;
    private Rid _bufParams;
    private Rid _uniformSetAtoB;
    private Rid _uniformSetBtoA;
    private bool _pingPongFlip;
    private int _queuedImpulseCount;
    private float _originWorldX;
    private float _originWorldZ;

    public bool GpuComputeActive { get; private set; }
    public int ActiveGridSize => GpuComputeActive ? GpuGridSize : _cpuFallback.GridSize;
    public float ActiveCellSpacing => GpuComputeActive ? GpuCellSpacingMeters : _cpuFallback.CellSpacingMeters;
    public float LastStepMs { get; private set; }
    public float OriginWorldX => _originWorldX;
    public float OriginWorldZ => _originWorldZ;

    public byte[] FieldRgbaBytes => GpuComputeActive ? _fieldRgba : _cpuFieldRgba;
    public byte[] ThermalRgbaBytes => GpuComputeActive ? _thermalRgba : _cpuThermalRgba;

    public GpuFluidVfxComputeRunner()
    {
        int totalTexels = GpuGridSize * GpuGridSize;
        _fieldRgba = new byte[totalTexels * 4];
        _thermalRgba = new byte[totalTexels * 4];
        _initCellFloats = new float[totalTexels * CellFloatCount];
        _initCellBytes = new byte[_initCellFloats.Length * 4];
    }

    public void InitializeFromCpuTemplate(UnifiedFluidVfxFieldEngine template64)
    {
        _originWorldX = template64.OriginWorldX;
        _originWorldZ = template64.OriginWorldZ;
        _cpuFallback.ConfigureOrigin(_originWorldX + 16.0f, _originWorldZ + 16.0f);

        // Upsample 64x64 stratigraphy/terrain template cleanly into 256x256 GPU initial state
        int srcN = template64.GridSize;
        for (int gz = 0; gz < GpuGridSize; gz++)
        {
            int sz = Math.Clamp((gz * srcN) / GpuGridSize, 0, srcN - 1);
            for (int gx = 0; gx < GpuGridSize; gx++)
            {
                int sx = Math.Clamp((gx * srcN) / GpuGridSize, 0, srcN - 1);
                ref readonly var sc = ref template64.GetCellRef(sx, sz);

                int baseIdx = (gz * GpuGridSize + gx) * CellFloatCount;
                _initCellFloats[baseIdx + 0] = sc.VelocityX;
                _initCellFloats[baseIdx + 1] = sc.VelocityZ;
                _initCellFloats[baseIdx + 2] = sc.WaterDepthH;
                _initCellFloats[baseIdx + 3] = sc.TemperatureK;
                _initCellFloats[baseIdx + 4] = sc.MoistureM;
                _initCellFloats[baseIdx + 5] = sc.LooseSedimentS;
                _initCellFloats[baseIdx + 6] = sc.SuspendedSilt;
                _initCellFloats[baseIdx + 7] = sc.DeformationD;
                _initCellFloats[baseIdx + 8] = sc.TurfRootLock01;
                _initCellFloats[baseIdx + 9] = sc.TerrainHeightY;
                _initCellFloats[baseIdx + 10] = sc.AirborneDust;
                _initCellFloats[baseIdx + 11] = sc.SteamIntensity;
                _initCellFloats[baseIdx + 12] = sc.FrostIntensity;
            }
        }

        for (int sz = 0; sz < srcN; sz++)
            for (int sx = 0; sx < srcN; sx++)
                _cpuFallback.GetCellRef(sx, sz) = template64.GetCellRef(sx, sz);

        if (DisplayServer.GetName() == "headless")
        {
            GpuComputeActive = false;
            return;
        }

        try
        {
            InitializeVulkanComputeDevice();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[GpuFluidVfxCompute] Vulkan compute init fallback to CPU: {ex.Message}");
            GpuComputeActive = false;
        }
    }

    private void InitializeVulkanComputeDevice()
    {
        _rd = RenderingServer.CreateLocalRenderingDevice();
        if (_rd == null)
        {
            GpuComputeActive = false;
            return;
        }

        string glslPath = ProjectSettings.GlobalizePath("res://Shaders/unified_fluid_vfx_compute.glsl");
        string glslSource = System.IO.File.ReadAllText(glslPath);
        // Strip optional #[compute] header line if present for RDShaderSource
        if (glslSource.StartsWith("#[compute]"))
        {
            int nl = glslSource.IndexOf('\n');
            if (nl >= 0) glslSource = glslSource.Substring(nl + 1);
        }

        using var src = new RDShaderSource { SourceCompute = glslSource };
        using var spirv = _rd.ShaderCompileSpirVFromSource(src);
        string compileErr = spirv.CompileErrorCompute;
        if (!string.IsNullOrEmpty(compileErr))
        {
            throw new InvalidOperationException($"GLSL compute compile error: {compileErr}");
        }

        _shaderRid = _rd.ShaderCreateFromSpirV(spirv);
        _pipelineRid = _rd.ComputePipelineCreate(_shaderRid);

        Buffer.BlockCopy(_initCellFloats, 0, _initCellBytes, 0, _initCellBytes.Length);
        _bufCellsA = _rd.StorageBufferCreate((uint)_initCellBytes.Length, _initCellBytes);
        _bufCellsB = _rd.StorageBufferCreate((uint)_initCellBytes.Length, _initCellBytes);
        _bufImpulses = _rd.StorageBufferCreate((uint)_impulseBytes.Length, _impulseBytes);

        uint outBytesLen = (uint)(GpuGridSize * GpuGridSize * 4);
        _bufOutField = _rd.StorageBufferCreate(outBytesLen);
        _bufOutThermal = _rd.StorageBufferCreate(outBytesLen);
        _bufParams = _rd.UniformBufferCreate((uint)_paramBytes.Length, _paramBytes);

        _uniformSetAtoB = CreateComputeUniformSet(_bufCellsA, _bufCellsB);
        _uniformSetBtoA = CreateComputeUniformSet(_bufCellsB, _bufCellsA);
        GpuComputeActive = true;
        GD.Print($"[GpuFluidVfxCompute] Vulkan RenderingDevice compute pipeline ONLINE ({GpuGridSize}x{GpuGridSize} @ {GpuCellSpacingMeters:F3}m/texel).");
    }

    private Rid CreateComputeUniformSet(Rid srcCells, Rid dstCells)
    {
        var list = new global::Godot.Collections.Array<RDUniform>();
        list.Add(MakeStorageUniform(0, srcCells));
        list.Add(MakeStorageUniform(1, dstCells));
        list.Add(MakeStorageUniform(2, _bufImpulses));
        list.Add(MakeStorageUniform(3, _bufOutField));
        list.Add(MakeStorageUniform(4, _bufOutThermal));

        var uParam = new RDUniform
        {
            UniformType = RenderingDevice.UniformType.UniformBuffer,
            Binding = 5
        };
        uParam.AddId(_bufParams);
        list.Add(uParam);

        return _rd!.UniformSetCreate(list, _shaderRid, 0);
    }

    private static RDUniform MakeStorageUniform(int binding, Rid buffer)
    {
        var u = new RDUniform
        {
            UniformType = RenderingDevice.UniformType.StorageBuffer,
            Binding = binding
        };
        u.AddId(buffer);
        return u;
    }

    public void EnqueueImpulse(in FluidVfxImpulseGpu imp)
    {
        if (!GpuComputeActive)
        {
            if (imp.Kind < 0.5f)
            {
                _cpuFallback.InjectSliderImpulse(imp.WorldX, imp.WorldZ, imp.RadiusOrArea, imp.DeltaTempK, imp.ForceOrDeltaH, imp.VelX, 0.0f, imp.VelZ);
            }
            else
            {
                _cpuFallback.ApplyPhysicalGroundContact(imp.WorldX, imp.WorldZ, imp.RadiusOrArea, imp.ForceOrDeltaH, imp.VelX, imp.VelZ);
            }
            return;
        }

        if (_queuedImpulseCount >= MaxImpulses) return;
        int b = _queuedImpulseCount * 8;
        _impulseStaging[b + 0] = imp.WorldX;
        _impulseStaging[b + 1] = imp.WorldZ;
        _impulseStaging[b + 2] = imp.RadiusOrArea;
        _impulseStaging[b + 3] = imp.ForceOrDeltaH;
        _impulseStaging[b + 4] = imp.DeltaTempK;
        _impulseStaging[b + 5] = imp.VelX;
        _impulseStaging[b + 6] = imp.VelZ;
        _impulseStaging[b + 7] = imp.Kind;
        _queuedImpulseCount++;
    }

    public void StepAndReadback(float dt, float windX, float windZ, float rainRate)
    {
        long t0 = Stopwatch.GetTimestamp();

        if (!GpuComputeActive || _rd == null)
        {
            _cpuFallback.Step(dt, windX, windZ, rainRate);
            _queuedImpulseCount = 0;
            _cpuFallback.PackGpuTextures(_cpuFieldRgba, _cpuThermalRgba);
            LastStepMs = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
            return;
        }

        // Write uints + floats into pre-allocated 48B params buffer (std140: uvec4 dims, vec4 env, vec4 weather)
        Span<uint> paramUints = MemoryMarshal.Cast<byte, uint>(_paramBytes.AsSpan());
        paramUints[0] = (uint)GpuGridSize;
        paramUints[1] = (uint)_queuedImpulseCount;
        paramUints[2] = 0;
        paramUints[3] = 0;

        _paramFloats[4] = dt;
        _paramFloats[5] = GpuCellSpacingMeters;
        _paramFloats[6] = _originWorldX;
        _paramFloats[7] = _originWorldZ;
        _paramFloats[8] = windX;
        _paramFloats[9] = windZ;
        _paramFloats[10] = rainRate;
        _paramFloats[11] = 0.0f;
        Buffer.BlockCopy(_paramFloats, 4 * 4, _paramBytes, 16, 32);

        _rd.BufferUpdate(_bufParams, 0, (uint)_paramBytes.Length, _paramBytes);

        if (_queuedImpulseCount > 0)
        {
            int copyBytes = _queuedImpulseCount * 32;
            Buffer.BlockCopy(_impulseStaging, 0, _impulseBytes, 0, copyBytes);
            _rd.BufferUpdate(_bufImpulses, 0, (uint)copyBytes, _impulseBytes);
        }
        _queuedImpulseCount = 0;

        Rid activeSet = _pingPongFlip ? _uniformSetBtoA : _uniformSetAtoB;
        long list = _rd.ComputeListBegin();
        _rd.ComputeListBindComputePipeline(list, _pipelineRid);
        _rd.ComputeListBindUniformSet(list, activeSet, 0);
        uint groups = (uint)(GpuGridSize / 8); // 32x32x1 workgroups
        _rd.ComputeListDispatch(list, groups, groups, 1);
        _rd.ComputeListEnd();

        _rd.Submit();
        _rd.Sync();

        byte[] fieldData = _rd.BufferGetData(_bufOutField);
        byte[] thermalData = _rd.BufferGetData(_bufOutThermal);
        Buffer.BlockCopy(fieldData, 0, _fieldRgba, 0, Math.Min(fieldData.Length, _fieldRgba.Length));
        Buffer.BlockCopy(thermalData, 0, _thermalRgba, 0, Math.Min(thermalData.Length, _thermalRgba.Length));

        _pingPongFlip = !_pingPongFlip;
        LastStepMs = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
    }

    public FluidVfxCell SampleSurfaceCell(int gx, int gz) => _cpuFallback.GetCellRef(
        Math.Clamp(gx * _cpuFallback.GridSize / ActiveGridSize, 0, _cpuFallback.GridSize - 1),
        Math.Clamp(gz * _cpuFallback.GridSize / ActiveGridSize, 0, _cpuFallback.GridSize - 1));

    public void Dispose()
    {
        if (_rd != null)
        {
            if (_uniformSetAtoB.IsValid) _rd.FreeRid(_uniformSetAtoB);
            if (_uniformSetBtoA.IsValid) _rd.FreeRid(_uniformSetBtoA);
            if (_pipelineRid.IsValid) _rd.FreeRid(_pipelineRid);
            if (_shaderRid.IsValid) _rd.FreeRid(_shaderRid);
            if (_bufCellsA.IsValid) _rd.FreeRid(_bufCellsA);
            if (_bufCellsB.IsValid) _rd.FreeRid(_bufCellsB);
            if (_bufImpulses.IsValid) _rd.FreeRid(_bufImpulses);
            if (_bufOutField.IsValid) _rd.FreeRid(_bufOutField);
            if (_bufOutThermal.IsValid) _rd.FreeRid(_bufOutThermal);
            if (_bufParams.IsValid) _rd.FreeRid(_bufParams);
            _rd.Free();
            _rd = null;
        }
        GpuComputeActive = false;
    }
}
