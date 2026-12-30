using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational condensation and harvesting regime of a <see cref="MoonstoneDewCondenserNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum MoonstoneCondenserStatus : byte
{
    IdleDry = 0,
    Condensing = 1,
    Trickling = 2,
    CisternFull = 3,
    SporeParched = 4,
    FrostChoked = 5,
    WeaveFouled = 6
}

/// <summary>
/// Dwarven and elven moonstone condensation architecture variants.
/// </summary>
public enum MoonstoneCondenserKind : byte
{
    MoonstonePlateArray = 0,
    SilverMistWeaveTower = 1
}

/// <summary>
/// Unmanaged state of a Moonstone Dew Condenser, Silver-Mesh Mist-Weave Catcher, and Subterranean Cistern Harvester.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="MoonstoneDewCondenserEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MoonstoneDewCondenserNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 PrevailingDraftDir;
    public float PlateAreaM2;
    public float WeaveAperture01;
    public float WeavePorosity01;
    public float MoonstoneChillPower01;
    public float AmbientCavernTempK;
    public float PlateSurfaceTempK;
    public float DewPointTempK;
    public float CavernHumidity01;
    public float SporeHumidityReserve01;
    public float SporeDepletionRatePerSec;
    public float VaporSupersaturation01;
    public float NucleationRateKgPerSec;
    public float DripTrickleLitersPerSec;
    public float CisternCapacityLiters;
    public float CisternVolumeLiters;
    public float CisternFill01;
    public float CisternOverflowLitersPerSec;
    public float FrostAccretion01;
    public float TotalHarvestedLiters;
    public float TotalDrainedLiters;
    public float TotalSporeMoistureDrawnKg;
    public uint OverflowEventCount;
    public int CoupledVoxelsSampled;
    public int CoupledDfCellsSampled;
    public MoonstoneCondenserStatus Status;
    public MoonstoneCondenserKind Kind;
    public byte IsActive;
    public byte CisternDrainValveOpen;
    public byte ManualDefrostRequested;
    public byte ManualCleanWeaveRequested;
    private byte _reserved0;
    private byte _reserved1;

    /// <summary>Ambient cavern temperature in Celsius.</summary>
    public readonly float AmbientCavernTempC => SimulationConstants.KelvinToCelsius(AmbientCavernTempK);

    /// <summary>Lunar-chill moonstone plate surface temperature in Celsius.</summary>
    public readonly float PlateSurfaceTempC => SimulationConstants.KelvinToCelsius(PlateSurfaceTempK);

    /// <summary>Cavern vapor dew-point temperature in Celsius.</summary>
    public readonly float DewPointTempC => SimulationConstants.KelvinToCelsius(DewPointTempK);

    /// <summary>Sub-cooling margin below the cavern dew point (positive when actively condensing).</summary>
    public readonly float DewPointMarginC => DewPointTempK - PlateSurfaceTempK;

    /// <summary>True when lunar-chill rime frost has choked plate nucleation sites.</summary>
    public readonly bool IsFrostChoked =>
        Status == MoonstoneCondenserStatus.FrostChoked ||
        FrostAccretion01 >= MoonstoneDewCondenserEngine.FrostChokeThreshold01;

    /// <summary>True when silver-mesh mist-weave porosity has fallen below the fouled threshold.</summary>
    public readonly bool IsWeaveFouled =>
        Status == MoonstoneCondenserStatus.WeaveFouled ||
        WeavePorosity01 <= MoonstoneDewCondenserEngine.WeaveFouledThreshold01;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="MoonstoneDewCondenserEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MoonstoneDewCondenserSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveCondenserCount;
    public int CondensingCount;
    public int TricklingCount;
    public int CisternFullCount;
    public int SporeParchedCount;
    public int FrostChokedCount;
    public int WeaveFouledCount;
    public float TotalNucleationKgPerSec;
    public float TotalDripTrickleLitersPerSec;
    public float TotalCisternVolumeLiters;
    public float TotalCisternCapacityLiters;
    public float MeanCisternFill01;
    public float MeanCavernHumidity01;
    public float MeanSporeReserve01;
    public float MeanPlateTempK;
    public float MeanDewPointTempK;
    public float TotalHarvestedLiters;
    public float TotalDrainedLiters;
    public float TotalSporeMoistureDrawnKg;
    public uint TotalOverflowEvents;
    public int CoupledVoxelsStepped;
    public int CoupledDfCellsStepped;
}

/// <summary>
/// Preallocated reference-type snapshot packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class MoonstoneDewCondenserSnapshot
{
    public MoonstoneDewCondenserSnapshotFrame Frame;
    public readonly MoonstoneDewCondenserNode[] Nodes =
        new MoonstoneDewCondenserNode[MoonstoneDewCondenserEngine.MaxCondensers];
    public int CondenserCount;
    public float MeanWeaveAperture01;
    public bool Initialized;

    public void CopyFrom(
        in MoonstoneDewCondenserSnapshotFrame frame,
        ReadOnlySpan<MoonstoneDewCondenserNode> sourceNodes,
        float meanWeaveAperture01 = 1.0f)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        CondenserCount = count;
        MeanWeaveAperture01 = meanWeaveAperture01;
        Initialized = true;
    }
}

/// <summary>
/// Pure C# 60 Hz deterministic Moonstone Dew Condenser, Silver-Mesh Mist-Weave Catcher,
/// and Subterranean Cistern Harvester engine.
/// Models lunar-chill moonstone radiative plate sub-cooling, Magnus-Tetens dew-point vapor
/// nucleation kinetics, silver-mesh mist-weave droplet coalescence, cavern spore-humidity
/// depletion, and potable cistern collection/overflow coupled to <see cref="VoxelWorld"/>,
/// <see cref="DfPressurizedHydrologyEngine"/>, and <see cref="CausalFluxBus"/>.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class MoonstoneDewCondenserEngine
{
    public const int MaxCondensers = 16;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const byte SourcePillarId = 26;

    public const float FreshWaterFreezeTempK = 273.15f;
    public const float DefaultCavernTempK = 285.15f; // 12.0 C damp cavern
    public const float MinTempK = 240.0f;
    public const float MaxTempK = 350.0f;

    public const float DefaultPlateAreaM2 = 4.80f;
    public const float MinPlateAreaM2 = 1.20f;
    public const float MaxPlateAreaM2 = 16.00f;
    public const float DefaultCisternCapacityLiters = 850.0f;
    public const float MinCisternCapacityLiters = 120.0f;
    public const float MaxCisternCapacityLiters = 6000.0f;
    public const float DefaultWeaveAperture01 = 0.85f;
    public const float DefaultMoonstoneChill01 = 0.78f;

    public const float FrostChokeThreshold01 = 0.72f;
    public const float WeaveFouledThreshold01 = 0.35f;
    public const float SporeParchedThreshold01 = 0.16f;
    public const float MaxLunarSubcoolK = 13.5f;

    private readonly MoonstoneDewCondenserNode[] _nodes = new MoonstoneDewCondenserNode[MaxCondensers];
    private readonly float[] _outflowAccumLiters = new float[MaxCondensers];
    private readonly float[] _sporeDepletionAccum = new float[MaxCondensers];
    private readonly float[] _fluxEmitAccum = new float[MaxCondensers];
    private readonly byte[] _wasCisternFull = new byte[MaxCondensers];

    private readonly MoonstoneDewCondenserSnapshot[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<MoonstoneDewCondenserSnapshot> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private int _condenserCount;
    private uint _nextNodeId = 1u;
    private MoonstoneDewCondenserSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private DfPressurizedHydrologyEngine? _hydrology;
    private int _hydrologyOffsetX;
    private int _hydrologyOffsetY;
    private int _hydrologyOffsetZ;

    public MoonstoneDewCondenserEngine()
    {
        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].MeanWeaveAperture01 = DefaultWeaveAperture01;
        _snapshotBuffer = new DoubleBufferedSnapshot<MoonstoneDewCondenserSnapshot>(_snapshotBuffers[0]);
    }

    public int CondenserCount => _condenserCount;
    public ref readonly MoonstoneDewCondenserSnapshotFrame LatestFrame => ref _latestFrame;
    public DoubleBufferedSnapshot<MoonstoneDewCondenserSnapshot> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<MoonstoneDewCondenserNode> Nodes => _nodes.AsSpan(0, _condenserCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;

    public void AttachHydrology(
        DfPressurizedHydrologyEngine? hydrology,
        int offsetX = 0,
        int offsetY = 0,
        int offsetZ = 0)
    {
        _hydrology = hydrology;
        _hydrologyOffsetX = offsetX;
        _hydrologyOffsetY = offsetY;
        _hydrologyOffsetZ = offsetZ;
    }

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        Array.Clear(_outflowAccumLiters, 0, _outflowAccumLiters.Length);
        Array.Clear(_sporeDepletionAccum, 0, _sporeDepletionAccum.Length);
        Array.Clear(_fluxEmitAccum, 0, _fluxEmitAccum.Length);
        Array.Clear(_wasCisternFull, 0, _wasCisternFull.Length);
        _condenserCount = 0;
        _nextNodeId = 1u;
        _latestFrame = default;
        PublishSnapshotInternal(DefaultWeaveAperture01);
    }

    public uint RegisterCondenser(
        Vector3 position,
        Vector3 prevailingDraftDir,
        MoonstoneCondenserKind kind = MoonstoneCondenserKind.MoonstonePlateArray,
        float plateAreaM2 = DefaultPlateAreaM2,
        float cisternCapacityLiters = DefaultCisternCapacityLiters,
        float weaveAperture01 = DefaultWeaveAperture01,
        float moonstoneChillPower01 = DefaultMoonstoneChill01,
        float initialCisternLiters = 45.0f,
        bool drainValveOpen = false)
    {
        if (_condenserCount >= MaxCondensers)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        Vector3 flatDraft = new(
            float.IsFinite(prevailingDraftDir.X) ? prevailingDraftDir.X : 1.0f,
            0.0f,
            float.IsFinite(prevailingDraftDir.Z) ? prevailingDraftDir.Z : 0.0f);
        Vector3 safeDraft = flatDraft.LengthSquared() > 1e-6f
            ? Vector3.Normalize(flatDraft)
            : Vector3.UnitX;

        float safeArea = float.IsFinite(plateAreaM2)
            ? Math.Clamp(plateAreaM2, MinPlateAreaM2, MaxPlateAreaM2)
            : DefaultPlateAreaM2;
        float safeCap = float.IsFinite(cisternCapacityLiters)
            ? Math.Clamp(cisternCapacityLiters, MinCisternCapacityLiters, MaxCisternCapacityLiters)
            : DefaultCisternCapacityLiters;
        float safeAperture = float.IsFinite(weaveAperture01)
            ? Math.Clamp(weaveAperture01, 0.0f, 1.0f)
            : DefaultWeaveAperture01;
        float safeChill = float.IsFinite(moonstoneChillPower01)
            ? Math.Clamp(moonstoneChillPower01, 0.0f, 1.0f)
            : DefaultMoonstoneChill01;
        float safeVol = float.IsFinite(initialCisternLiters)
            ? Math.Clamp(initialCisternLiters, 0.0f, safeCap)
            : 0.0f;

        uint id = _nextNodeId++;
        int slot = _condenserCount;
        float initialDewK = ComputeDewPointTempK(DefaultCavernTempK, 0.72f);

        _nodes[slot] = new MoonstoneDewCondenserNode
        {
            NodeId = id,
            Position = safePos,
            PrevailingDraftDir = safeDraft,
            PlateAreaM2 = safeArea,
            WeaveAperture01 = safeAperture,
            WeavePorosity01 = 1.0f,
            MoonstoneChillPower01 = safeChill,
            AmbientCavernTempK = DefaultCavernTempK,
            PlateSurfaceTempK = DefaultCavernTempK - (safeChill * 7.5f),
            DewPointTempK = initialDewK,
            CavernHumidity01 = 0.72f,
            SporeHumidityReserve01 = 0.65f,
            CisternCapacityLiters = safeCap,
            CisternVolumeLiters = safeVol,
            CisternFill01 = safeCap > 0.0f ? safeVol / safeCap : 0.0f,
            Status = MoonstoneCondenserStatus.IdleDry,
            Kind = kind,
            IsActive = 1,
            CisternDrainValveOpen = drainValveOpen ? (byte)1 : (byte)0
        };

        _outflowAccumLiters[slot] = 0.0f;
        _sporeDepletionAccum[slot] = 0.0f;
        _fluxEmitAccum[slot] = 0.0f;
        _wasCisternFull[slot] = safeVol >= safeCap * 0.995f ? (byte)1 : (byte)0;
        _condenserCount++;
        return id;
    }

    public bool SetWeaveAperture(uint nodeId, float aperture01)
    {
        if (!float.IsFinite(aperture01))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].WeaveAperture01 = Math.Clamp(aperture01, 0.0f, 1.0f);
        return true;
    }

    public int SetAllWeaveApertures(float aperture01)
    {
        if (!float.IsFinite(aperture01))
        {
            return 0;
        }
        float clamped = Math.Clamp(aperture01, 0.0f, 1.0f);
        int updated = 0;
        for (int i = 0; i < _condenserCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].WeaveAperture01 = clamped;
                updated++;
            }
        }
        return updated;
    }

    public bool SetMoonstoneChill(uint nodeId, float chillPower01)
    {
        if (!float.IsFinite(chillPower01))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].MoonstoneChillPower01 = Math.Clamp(chillPower01, 0.0f, 1.0f);
        return true;
    }

    public bool SetCisternDrainValve(uint nodeId, bool open)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].CisternDrainValveOpen = open ? (byte)1 : (byte)0;
        return true;
    }

    public int SetAllCisternDrainValves(bool open)
    {
        byte val = open ? (byte)1 : (byte)0;
        int updated = 0;
        for (int i = 0; i < _condenserCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].CisternDrainValveOpen = val;
                updated++;
            }
        }
        return updated;
    }

    /// <summary>
    /// Draws up to <paramref name="requestedLiters"/> of potable dew water directly from a condenser cistern.
    /// Returns the actual liters withdrawn.
    /// </summary>
    public float DrainCistern(uint nodeId, float requestedLiters = float.MaxValue)
    {
        if (!float.IsFinite(requestedLiters) && requestedLiters != float.MaxValue)
        {
            return 0.0f;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0 || requestedLiters <= 0.0f)
        {
            return 0.0f;
        }

        ref MoonstoneDewCondenserNode node = ref _nodes[idx];
        float withdrawn = MathF.Min(node.CisternVolumeLiters, requestedLiters);
        node.CisternVolumeLiters = MathF.Max(0.0f, node.CisternVolumeLiters - withdrawn);
        node.CisternFill01 = node.CisternCapacityLiters > 0.0f
            ? node.CisternVolumeLiters / node.CisternCapacityLiters
            : 0.0f;
        node.TotalDrainedLiters += withdrawn;
        _outflowAccumLiters[idx] += withdrawn;
        if (node.CisternFill01 < 0.98f)
        {
            _wasCisternFull[idx] = 0;
        }
        return withdrawn;
    }

    public float DrainAllCisterns()
    {
        float total = 0.0f;
        for (int i = 0; i < _condenserCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                total += DrainCistern(_nodes[i].NodeId, float.MaxValue);
            }
        }
        return total;
    }

    public bool TriggerDefrost(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualDefrostRequested = 1;
        return true;
    }

    public int DefrostAll()
    {
        int count = 0;
        for (int i = 0; i < _condenserCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualDefrostRequested = 1;
                count++;
            }
        }
        return count;
    }

    public bool CleanMistWeave(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualCleanWeaveRequested = 1;
        return true;
    }

    public int CleanAllMistWeaves()
    {
        int count = 0;
        for (int i = 0; i < _condenserCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualCleanWeaveRequested = 1;
                count++;
            }
        }
        return count;
    }

    public bool TryGetNode(uint nodeId, out MoonstoneDewCondenserNode node)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx >= 0)
        {
            node = _nodes[idx];
            return true;
        }
        node = default;
        return false;
    }

    private int FindNodeIndex(uint nodeId)
    {
        for (int i = 0; i < _condenserCount; i++)
        {
            if (_nodes[i].NodeId == nodeId)
            {
                return i;
            }
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Pure Thermodynamic & Nucleation Kinetics Helpers
    // ------------------------------------------------------------------------

    /// <summary>
    /// Magnus-Tetens dew-point temperature in Kelvin given ambient temperature and relative humidity [0.05..1.0].
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeDewPointTempK(float ambientTempK, float relativeHumidity01)
    {
        float safeTempK = float.IsFinite(ambientTempK) ? Math.Clamp(ambientTempK, MinTempK, MaxTempK) : DefaultCavernTempK;
        float tempC = SimulationConstants.KelvinToCelsius(safeTempK);
        float rh = float.IsFinite(relativeHumidity01) ? Math.Clamp(relativeHumidity01, 0.05f, 1.0f) : 0.50f;

        const float a = 17.625f;
        const float b = 243.04f;
        float gamma = ((a * tempC) / MathF.Max(1.0f, b + tempC)) + MathF.Log(rh);
        float denom = MathF.Max(0.25f, a - gamma);
        float dewC = (b * gamma) / denom;
        return Math.Clamp(SimulationConstants.CelsiusToKelvin(dewC), MinTempK, safeTempK);
    }

    /// <summary>
    /// Saturation vapor density in g/m³ at a given Kelvin temperature (ideal gas water-vapor approximation).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeSaturationVaporDensityGM3(float tempK)
    {
        float safeTempK = float.IsFinite(tempK) ? Math.Clamp(tempK, MinTempK, MaxTempK) : DefaultCavernTempK;
        float tempC = SimulationConstants.KelvinToCelsius(safeTempK);
        float satPressureHpa = 6.1094f * MathF.Exp((17.625f * tempC) / MathF.Max(1.0f, tempC + 243.04f));
        return Math.Clamp((216.7f * satPressureHpa) / safeTempK, 0.2f, 120.0f);
    }

    // ------------------------------------------------------------------------
    // Fixed 60 Hz Simulation Update
    // ------------------------------------------------------------------------

    public MoonstoneDewCondenserSnapshotFrame UpdateSimulation(
        ulong tickIndex,
        float deltaTime = FixedDeltaTime,
        VoxelWorld? voxelWorld = null,
        DfPressurizedHydrologyEngine? hydrology = null,
        CausalFluxBus? fluxBus = null,
        int hydrologyOffsetX = 0,
        int hydrologyOffsetY = 0,
        int hydrologyOffsetZ = 0)
    {
        float dt = (float.IsFinite(deltaTime) && deltaTime > 0.0f)
            ? Math.Clamp(deltaTime, 0.001f, 0.05f)
            : FixedDeltaTime;

        fluxBus ??= _fluxBus;
        hydrology ??= _hydrology;
        if (hydrology == _hydrology && hydrologyOffsetX == 0 && hydrologyOffsetY == 0 && hydrologyOffsetZ == 0)
        {
            hydrologyOffsetX = _hydrologyOffsetX;
            hydrologyOffsetY = _hydrologyOffsetY;
            hydrologyOffsetZ = _hydrologyOffsetZ;
        }

        int activeCount = 0;
        int condensingCount = 0;
        int tricklingCount = 0;
        int cisternFullCount = 0;
        int sporeParchedCount = 0;
        int frostChokedCount = 0;
        int weaveFouledCount = 0;

        float totalNucleation = 0.0f;
        float totalTrickle = 0.0f;
        float totalCisternVol = 0.0f;
        float totalCisternCap = 0.0f;
        float sumFill01 = 0.0f;
        float sumHumidity01 = 0.0f;
        float sumSporeReserve01 = 0.0f;
        float sumPlateTempK = 0.0f;
        float sumDewPointK = 0.0f;
        float totalHarvested = 0.0f;
        float totalDrained = 0.0f;
        float totalSporeDrawn = 0.0f;
        uint totalOverflows = 0u;
        int coupledVoxels = 0;
        int coupledDfCells = 0;
        float sumAperture = 0.0f;

        Span<MoonstoneDewCondenserNode> nodes = _nodes.AsSpan(0, _condenserCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref MoonstoneDewCondenserNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }
            activeCount++;
            sumAperture += node.WeaveAperture01;

            if (node.ManualCleanWeaveRequested != 0)
            {
                node.ManualCleanWeaveRequested = 0;
                node.WeavePorosity01 = 1.0f;
            }

            // 1. Sample surrounding cavern air moisture, fungal spore-humidity, water pools, & hydrology
            SampleCavernMistNeighborhood(
                in node,
                voxelWorld,
                hydrology,
                hydrologyOffsetX,
                hydrologyOffsetY,
                hydrologyOffsetZ,
                out float sampledTempK,
                out float sampledHumidity01,
                out float sampledSporeReserve01,
                out float mistDraftSpeedMps,
                out float sporeLoad01,
                out int voxelsSampled,
                out int dfCellsSampled);

            // Apply CausalFluxBus thermal heat waves, hydrology mist uplift, and kinetic/seismic dust
            if (fluxBus != null)
            {
                Vector3 weavePos = ComputeMistWeavePosition(in node);
                float thermalFlux = fluxBus.Sample(weavePos, CausalFluxKind.Thermal, tickIndex);
                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    sampledTempK = Math.Clamp(sampledTempK + MathF.Min(45.0f, thermalFlux * 4.5f), MinTempK, MaxTempK);
                }

                float hydroFlux = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, tickIndex);
                if (float.IsFinite(hydroFlux) && hydroFlux > 0.0f)
                {
                    sampledHumidity01 = Math.Clamp(sampledHumidity01 + MathF.Min(0.28f, hydroFlux * 0.045f), 0.05f, 1.0f);
                    mistDraftSpeedMps += MathF.Min(2.4f, hydroFlux * 0.25f);
                }

                float shockFlux = fluxBus.Sample(weavePos, CausalFluxKind.KineticShockwave, tickIndex);
                float seismicFlux = fluxBus.Sample(weavePos, CausalFluxKind.SeismicStrain, tickIndex);
                float dustShake = (float.IsFinite(shockFlux) ? shockFlux : 0.0f) +
                                  (float.IsFinite(seismicFlux) ? seismicFlux : 0.0f);
                if (dustShake > 3.0f)
                {
                    float foulDelta = Math.Clamp((dustShake - 3.0f) * 0.008f * dt, 0.0f, 0.10f);
                    node.WeavePorosity01 = MathF.Max(0.10f, node.WeavePorosity01 - foulDelta);
                }
            }

            if (node.ManualDefrostRequested != 0)
            {
                node.FrostAccretion01 = MathF.Max(0.0f, node.FrostAccretion01 - (1.85f * dt));
                node.PlateSurfaceTempK = MathF.Max(node.PlateSurfaceTempK, FreshWaterFreezeTempK + 2.0f);
                if (node.FrostAccretion01 <= 0.02f)
                {
                    node.ManualDefrostRequested = 0;
                }
            }

            // Relax ambient cavern state & spore humidity reserve
            node.AmbientCavernTempK += (sampledTempK - node.AmbientCavernTempK) * Math.Clamp(1.1f * dt, 0.0f, 1.0f);
            node.AmbientCavernTempK = Math.Clamp(node.AmbientCavernTempK, MinTempK, MaxTempK);
            node.CavernHumidity01 += (sampledHumidity01 - node.CavernHumidity01) * Math.Clamp(0.9f * dt, 0.0f, 1.0f);
            node.CavernHumidity01 = Math.Clamp(node.CavernHumidity01, 0.05f, 1.0f);
            node.SporeHumidityReserve01 += (sampledSporeReserve01 - node.SporeHumidityReserve01) * Math.Clamp(0.65f * dt, 0.0f, 1.0f);
            node.SporeHumidityReserve01 = Math.Clamp(node.SporeHumidityReserve01, 0.0f, 1.0f);

            node.CoupledVoxelsSampled = voxelsSampled;
            node.CoupledDfCellsSampled = dfCellsSampled;
            coupledVoxels += voxelsSampled;
            coupledDfCells += dfCellsSampled;

            // 2. Lunar-Chill Moonstone Plate Radiative Cooling & Dew-Point Supersaturation
            float kindChillMult = node.Kind == MoonstoneCondenserKind.MoonstonePlateArray ? 1.15f : 0.92f;
            float frostInsulation = 1.0f - (0.58f * node.FrostAccretion01);
            float lunarSubcoolK = MaxLunarSubcoolK * node.MoonstoneChillPower01 * kindChillMult * frostInsulation;
            float targetPlateTempK = Math.Clamp(node.AmbientCavernTempK - lunarSubcoolK, MinTempK, MaxTempK);

            node.PlateSurfaceTempK += (targetPlateTempK - node.PlateSurfaceTempK) * Math.Clamp(1.4f * dt, 0.0f, 1.0f);
            node.PlateSurfaceTempK = Math.Clamp(node.PlateSurfaceTempK, MinTempK, MaxTempK);
            node.DewPointTempK = ComputeDewPointTempK(node.AmbientCavernTempK, node.CavernHumidity01);

            float dewMarginK = node.DewPointTempK - node.PlateSurfaceTempK;
            float supersat01 = dewMarginK > 0.0f
                ? Math.Clamp(dewMarginK / 10.0f, 0.0f, 1.0f)
                : 0.0f;
            node.VaporSupersaturation01 = supersat01;

            // Frost accretion when moonstone plates drop below 0 C in humid air
            if (node.PlateSurfaceTempK < FreshWaterFreezeTempK && node.CavernHumidity01 > 0.20f && node.ManualDefrostRequested == 0)
            {
                float subZeroDrive = Math.Clamp((FreshWaterFreezeTempK - node.PlateSurfaceTempK) / 8.0f, 0.05f, 1.5f);
                float frostRate = 0.014f * subZeroDrive * node.CavernHumidity01;
                node.FrostAccretion01 = Math.Clamp(node.FrostAccretion01 + (frostRate * dt), 0.0f, 1.0f);
            }
            else if (node.PlateSurfaceTempK > FreshWaterFreezeTempK + 0.6f)
            {
                float meltRate = Math.Clamp((node.PlateSurfaceTempK - FreshWaterFreezeTempK) * 0.032f, 0.005f, 0.30f);
                node.FrostAccretion01 = MathF.Max(0.0f, node.FrostAccretion01 - (meltRate * dt));
            }

            // 3. Vapor-Drip Nucleation & Silver-Mesh Mist-Weave Droplet Coalescence
            float vaporDensityGM3 = ComputeSaturationVaporDensityGM3(node.AmbientCavernTempK) * node.CavernHumidity01;
            float frostBlockFactor = 1.0f - (0.78f * node.FrostAccretion01);
            float plateNucleationKgS = supersat01 > 0.01f
                ? (node.PlateAreaM2 * 0.018f * supersat01 * (vaporDensityGM3 * 0.09f) * frostBlockFactor)
                : 0.0f;

            float kindWeaveMult = node.Kind == MoonstoneCondenserKind.SilverMistWeaveTower ? 1.42f : 0.95f;
            float weaveAreaM2 = node.PlateAreaM2 * (0.65f + 0.85f * node.WeaveAperture01) * kindWeaveMult;
            float sporeSustenanceFactor = Math.Clamp(0.35f + (0.65f * node.SporeHumidityReserve01), 0.25f, 1.0f);
            float mistCaptureKgS = (node.WeaveAperture01 > 0.02f && node.CavernHumidity01 > 0.18f)
                ? (weaveAreaM2 * node.WeavePorosity01 * mistDraftSpeedMps * (vaporDensityGM3 * 0.012f) * sporeSustenanceFactor)
                : 0.0f;

            float totalNucleationKgS = Math.Clamp(plateNucleationKgS + mistCaptureKgS, 0.0f, 3.50f);
            node.NucleationRateKgPerSec = totalNucleationKgS;

            // Gentle fouling of silver mist-weave from airborne cavern spores during active capture
            if (mistCaptureKgS > 0.01f && sporeLoad01 > 0.05f)
            {
                float foulRate = 0.0022f * sporeLoad01 * node.WeaveAperture01;
                node.WeavePorosity01 = MathF.Max(0.12f, node.WeavePorosity01 - (foulRate * dt));
            }

            // Spore-humidity depletion from surrounding fungal cavern voxels
            float sporeDrawKgS = totalNucleationKgS * (0.35f + 0.55f * sporeLoad01);
            node.SporeDepletionRatePerSec = sporeDrawKgS;
            float sporeDrawnStepKg = sporeDrawKgS * dt;
            node.TotalSporeMoistureDrawnKg += sporeDrawnStepKg;
            _sporeDepletionAccum[i] += sporeDrawnStepKg;

            // 4. Subterranean Cistern Collection, Potable Trickle & Overflow
            // 1 kg potable dew = 1 liter; frost choke retains moisture on plates instead of dripping
            float dripEfficiency = 1.0f - (0.65f * node.FrostAccretion01);
            float dripTrickleLps = totalNucleationKgS * dripEfficiency;
            node.DripTrickleLitersPerSec = dripTrickleLps;

            float harvestedStepL = dripTrickleLps * dt;
            node.TotalHarvestedLiters += harvestedStepL;
            node.CisternVolumeLiters += harvestedStepL;

            float drainOutflowLps = 0.0f;
            if (node.CisternDrainValveOpen != 0 && node.CisternVolumeLiters > 0.01f)
            {
                float maxValveLps = 1.65f;
                float drainStepL = MathF.Min(node.CisternVolumeLiters, maxValveLps * dt);
                node.CisternVolumeLiters -= drainStepL;
                node.TotalDrainedLiters += drainStepL;
                _outflowAccumLiters[i] += drainStepL;
                drainOutflowLps = drainStepL / dt;
            }

            float overflowLps = 0.0f;
            if (node.CisternVolumeLiters > node.CisternCapacityLiters)
            {
                float excessL = node.CisternVolumeLiters - node.CisternCapacityLiters;
                node.CisternVolumeLiters = node.CisternCapacityLiters;
                overflowLps = excessL / dt;
                _outflowAccumLiters[i] += excessL;
                if (_wasCisternFull[i] == 0)
                {
                    node.OverflowEventCount++;
                    _wasCisternFull[i] = 1;
                }
            }
            else if (node.CisternVolumeLiters < node.CisternCapacityLiters * 0.96f)
            {
                _wasCisternFull[i] = 0;
            }

            node.CisternOverflowLitersPerSec = overflowLps + drainOutflowLps;
            node.CisternFill01 = node.CisternCapacityLiters > 0.0f
                ? Math.Clamp(node.CisternVolumeLiters / node.CisternCapacityLiters, 0.0f, 1.0f)
                : 0.0f;

            // 5. Couple Potable Cistern Trickle & Spore-Humidity Depletion to VoxelWorld, Hydrology & CausalFluxBus
            if (voxelWorld != null && (tickIndex % 6UL) == 0UL)
            {
                CoupleCondenserToVoxelWorld(
                    in node,
                    voxelWorld,
                    ref _outflowAccumLiters[i],
                    ref _sporeDepletionAccum[i]);
            }

            if (hydrology != null)
            {
                CoupleCondenserToHydrology(
                    in node,
                    hydrology,
                    hydrologyOffsetX,
                    hydrologyOffsetY,
                    hydrologyOffsetZ);
            }

            if (fluxBus != null)
            {
                EmitCondenserCausalFlux(in node, fluxBus, tickIndex, ref _fluxEmitAccum[i]);
            }

            // 6. Operational Status Classification
            if (node.FrostAccretion01 >= FrostChokeThreshold01)
            {
                node.Status = MoonstoneCondenserStatus.FrostChoked;
                frostChokedCount++;
            }
            else if (node.WeavePorosity01 <= WeaveFouledThreshold01)
            {
                node.Status = MoonstoneCondenserStatus.WeaveFouled;
                weaveFouledCount++;
            }
            else if (node.CisternFill01 >= 0.995f)
            {
                node.Status = MoonstoneCondenserStatus.CisternFull;
                cisternFullCount++;
            }
            else if (node.SporeHumidityReserve01 <= SporeParchedThreshold01 && sporeLoad01 > 0.05f)
            {
                node.Status = MoonstoneCondenserStatus.SporeParched;
                sporeParchedCount++;
            }
            else if (dripTrickleLps >= 0.035f)
            {
                node.Status = MoonstoneCondenserStatus.Trickling;
                tricklingCount++;
            }
            else if (totalNucleationKgS >= 0.008f)
            {
                node.Status = MoonstoneCondenserStatus.Condensing;
                condensingCount++;
            }
            else
            {
                node.Status = MoonstoneCondenserStatus.IdleDry;
            }

            totalNucleation += node.NucleationRateKgPerSec;
            totalTrickle += node.DripTrickleLitersPerSec;
            totalCisternVol += node.CisternVolumeLiters;
            totalCisternCap += node.CisternCapacityLiters;
            sumFill01 += node.CisternFill01;
            sumHumidity01 += node.CavernHumidity01;
            sumSporeReserve01 += node.SporeHumidityReserve01;
            sumPlateTempK += node.PlateSurfaceTempK;
            sumDewPointK += node.DewPointTempK;
            totalHarvested += node.TotalHarvestedLiters;
            totalDrained += node.TotalDrainedLiters;
            totalSporeDrawn += node.TotalSporeMoistureDrawnKg;
            totalOverflows += node.OverflowEventCount;
        }

        float meanAperture = activeCount > 0 ? sumAperture / activeCount : DefaultWeaveAperture01;
        _latestFrame = new MoonstoneDewCondenserSnapshotFrame
        {
            MicroTickIndex = tickIndex,
            ActiveCondenserCount = activeCount,
            CondensingCount = condensingCount,
            TricklingCount = tricklingCount,
            CisternFullCount = cisternFullCount,
            SporeParchedCount = sporeParchedCount,
            FrostChokedCount = frostChokedCount,
            WeaveFouledCount = weaveFouledCount,
            TotalNucleationKgPerSec = totalNucleation,
            TotalDripTrickleLitersPerSec = totalTrickle,
            TotalCisternVolumeLiters = totalCisternVol,
            TotalCisternCapacityLiters = totalCisternCap,
            MeanCisternFill01 = activeCount > 0 ? sumFill01 / activeCount : 0.0f,
            MeanCavernHumidity01 = activeCount > 0 ? sumHumidity01 / activeCount : 0.0f,
            MeanSporeReserve01 = activeCount > 0 ? sumSporeReserve01 / activeCount : 0.0f,
            MeanPlateTempK = activeCount > 0 ? sumPlateTempK / activeCount : DefaultCavernTempK,
            MeanDewPointTempK = activeCount > 0 ? sumDewPointK / activeCount : DefaultCavernTempK,
            TotalHarvestedLiters = totalHarvested,
            TotalDrainedLiters = totalDrained,
            TotalSporeMoistureDrawnKg = totalSporeDrawn,
            TotalOverflowEvents = totalOverflows,
            CoupledVoxelsStepped = coupledVoxels,
            CoupledDfCellsStepped = coupledDfCells
        };

        PublishSnapshotInternal(meanAperture);
        return _latestFrame;
    }

    public void CaptureSnapshot(MoonstoneDewCondenserSnapshot targetBuffer)
    {
        float meanAperture = ComputeMeanWeaveAperture();
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _condenserCount), meanAperture);
    }

    private float ComputeMeanWeaveAperture()
    {
        int active = 0;
        float sum = 0.0f;
        for (int i = 0; i < _condenserCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                active++;
                sum += _nodes[i].WeaveAperture01;
            }
        }
        return active > 0 ? sum / active : DefaultWeaveAperture01;
    }

    private void PublishSnapshotInternal(float meanWeaveAperture01)
    {
        _snapshotBufferIdx ^= 1;
        MoonstoneDewCondenserSnapshot next = _snapshotBuffers[_snapshotBufferIdx];
        next.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _condenserCount), meanWeaveAperture01);
        _snapshotBuffer.Publish(next);
    }

    // ------------------------------------------------------------------------
    // Spatial Coupling (VoxelWorld, DfPressurizedHydrologyEngine, CausalFluxBus)
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeMistWeavePosition(in MoonstoneDewCondenserNode node) =>
        node.Position + new Vector3(0.0f, node.Kind == MoonstoneCondenserKind.SilverMistWeaveTower ? 2.4f : 1.55f, 0.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeCisternOutfallPosition(in MoonstoneDewCondenserNode node) =>
        node.Position + (node.PrevailingDraftDir * 2.15f) - new Vector3(0.0f, 0.45f, 0.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsSporeOrFungalMaterial(MaterialId mat) =>
        mat == MaterialId.FloraSporeCap ||
        mat == MaterialId.FloraBioluminescentFungus ||
        mat == MaterialId.FloraPlumpHelmet ||
        mat == MaterialId.WoodTowerCap;

    private static void SampleCavernMistNeighborhood(
        in MoonstoneDewCondenserNode node,
        VoxelWorld? voxelWorld,
        DfPressurizedHydrologyEngine? hydrology,
        int offsetX,
        int offsetY,
        int offsetZ,
        out float sampledTempK,
        out float sampledHumidity01,
        out float sampledSporeReserve01,
        out float mistDraftSpeedMps,
        out float sporeLoad01,
        out int voxelsSampled,
        out int dfCellsSampled)
    {
        sampledTempK = DefaultCavernTempK;
        sampledHumidity01 = 0.62f;
        sampledSporeReserve01 = 0.55f;
        mistDraftSpeedMps = 0.85f;
        sporeLoad01 = 0.0f;
        voxelsSampled = 0;
        dfCellsSampled = 0;

        int ix = (int)MathF.Floor(node.Position.X);
        int iy = (int)MathF.Floor(node.Position.Y);
        int iz = (int)MathF.Floor(node.Position.Z);

        if (voxelWorld != null)
        {
            float tempSum = 0.0f;
            int tempCount = 0;
            float moistureSum = 0.0f;
            int moistureCount = 0;
            float sporeMoistureSum = 0.0f;
            int sporeHits = 0;
            int waterHits = 0;

            for (int dz = -2; dz <= 2; dz += 2)
            {
                for (int dy = 0; dy <= 3; dy++)
                {
                    for (int dx = -2; dx <= 2; dx += 2)
                    {
                        Voxel v = voxelWorld.GetVoxel(ix + dx, iy + dy, iz + dz);
                        voxelsSampled++;
                        if (v.TemperatureK > 0)
                        {
                            tempSum += v.TemperatureK;
                            tempCount++;
                        }

                        float m01 = v.Sliders.MoistureSlider;
                        moistureSum += m01;
                        moistureCount++;

                        if (IsSporeOrFungalMaterial(v.Material))
                        {
                            sporeHits++;
                            sporeMoistureSum += MathF.Max(0.10f, m01);
                        }
                        else if (v.Material == MaterialId.LiquidWater && v.FluidVolume > 0)
                        {
                            waterHits++;
                        }
                    }
                }
            }

            if (tempCount > 0)
            {
                sampledTempK = Math.Clamp(tempSum / tempCount, MinTempK, MaxTempK);
            }

            float meanMoisture = moistureCount > 0 ? moistureSum / moistureCount : 0.45f;
            float waterBoost = Math.Clamp(waterHits * 0.08f, 0.0f, 0.30f);
            float sporeBoost = Math.Clamp(sporeHits * 0.06f, 0.0f, 0.25f);
            sampledHumidity01 = Math.Clamp(0.42f + (meanMoisture * 0.36f) + waterBoost + sporeBoost, 0.10f, 0.98f);
            sporeLoad01 = Math.Clamp(sporeHits / 8.0f, 0.0f, 1.0f);
            sampledSporeReserve01 = sporeHits > 0
                ? Math.Clamp(sporeMoistureSum / sporeHits, 0.05f, 1.0f)
                : Math.Clamp(meanMoisture, 0.10f, 0.85f);
        }

        if (hydrology != null)
        {
            int hx = ix - offsetX;
            int hy = iy - offsetY;
            int hz = iz - offsetZ;
            for (int dy = 0; dy <= 1; dy++)
            {
                if (hydrology.TryGetCellSample(hx, hy + dy, hz, out DfPressurizedFluidCell hCell))
                {
                    dfCellsSampled++;
                    if (!hCell.IsSolid && hCell.HasFluid)
                    {
                        sampledHumidity01 = Math.Clamp(sampledHumidity01 + (hCell.WaterDepth / 28.0f), 0.10f, 1.0f);
                        mistDraftSpeedMps = MathF.Max(mistDraftSpeedMps, 0.65f + (hCell.VelocityMagnitude * 0.45f));
                    }
                }
            }
        }
    }

    private static void CoupleCondenserToVoxelWorld(
        in MoonstoneDewCondenserNode node,
        VoxelWorld voxelWorld,
        ref float outflowAccumLiters,
        ref float sporeDepletionAccum)
    {
        // 1. Deplete moisture on nearby spore/fungal cavern voxels when mist harvesting outpaces recharge
        if (sporeDepletionAccum >= 0.45f)
        {
            int ix = (int)MathF.Floor(node.Position.X);
            int iy = (int)MathF.Floor(node.Position.Y);
            int iz = (int)MathF.Floor(node.Position.Z);
            float drainDelta = Math.Clamp(sporeDepletionAccum * 0.035f, 0.02f, 0.18f);

            bool depletedAny = false;
            for (int dz = -2; dz <= 2 && !depletedAny; dz += 2)
            {
                for (int dy = 0; dy <= 2 && !depletedAny; dy++)
                {
                    for (int dx = -2; dx <= 2; dx += 2)
                    {
                        Voxel v = voxelWorld.GetVoxel(ix + dx, iy + dy, iz + dz);
                        if (IsSporeOrFungalMaterial(v.Material) && v.Sliders.MoistureSlider > 0.06f)
                        {
                            float nextMoisture = MathF.Max(0.04f, v.Sliders.MoistureSlider - drainDelta);
                            voxelWorld.SetVoxel(ix + dx, iy + dy, iz + dz, v.WithMoisture(nextMoisture));
                            depletedAny = true;
                            break;
                        }
                    }
                }
            }

            sporeDepletionAccum = depletedAny
                ? MathF.Max(0.0f, sporeDepletionAccum - 0.45f)
                : MathF.Min(sporeDepletionAccum, 2.0f);
        }

        // 2. Discharge potable cistern trickle / overflow as real LiquidWater voxels at cistern outfall
        if (outflowAccumLiters >= 6.0f)
        {
            Vector3 outfall = ComputeCisternOutfallPosition(in node);
            int ox = (int)MathF.Floor(outfall.X);
            int oy = (int)MathF.Floor(outfall.Y);
            int oz = (int)MathF.Floor(outfall.Z);
            ushort waterTempK = (ushort)Math.Clamp((int)MathF.Round(MathF.Max(FreshWaterFreezeTempK + 2.0f, node.PlateSurfaceTempK + 3.0f)), 275, 340);
            byte addVol = (byte)Math.Clamp((int)(outflowAccumLiters * 2.5f), 12, 64);

            Voxel outVox = voxelWorld.GetVoxel(ox, oy, oz);
            if (outVox.IsAir)
            {
                voxelWorld.SetVoxel(ox, oy, oz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    waterTempK,
                    0,
                    fluidVolume: addVol));
                outflowAccumLiters = MathF.Max(0.0f, outflowAccumLiters - 6.0f);
            }
            else if (outVox.Material == MaterialId.LiquidWater && outVox.FluidVolume < 245)
            {
                byte nextVol = (byte)Math.Min(255, outVox.FluidVolume + addVol);
                voxelWorld.SetVoxel(ox, oy, oz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    waterTempK,
                    outVox.Bioluminescence,
                    fluidVolume: nextVol));
                outflowAccumLiters = MathF.Max(0.0f, outflowAccumLiters - 6.0f);
            }
            else
            {
                outflowAccumLiters = MathF.Min(outflowAccumLiters, 24.0f);
            }
        }
    }

    private static void CoupleCondenserToHydrology(
        in MoonstoneDewCondenserNode node,
        DfPressurizedHydrologyEngine hydrology,
        int offsetX,
        int offsetY,
        int offsetZ)
    {
        if (node.CisternOverflowLitersPerSec <= 0.08f)
        {
            return;
        }

        Vector3 outfall = ComputeCisternOutfallPosition(in node);
        int hx = (int)MathF.Floor(outfall.X) - offsetX;
        int hy = (int)MathF.Floor(outfall.Y) - offsetY;
        int hz = (int)MathF.Floor(outfall.Z) - offsetZ;
        if (!hydrology.InBounds(hx, hy, hz))
        {
            return;
        }

        ref DfPressurizedFluidCell cell = ref hydrology.GetCell(hx, hy, hz);
        if (cell.IsSolid)
        {
            return;
        }

        byte addDepth = node.CisternOverflowLitersPerSec > 1.2f ? (byte)2 : (byte)1;
        hydrology.AddWater(hx, hy, hz, addDepth);

        float outflowVel = Math.Clamp(0.35f + (node.CisternOverflowLitersPerSec * 0.45f), 0.35f, 4.5f);
        cell.FlowVelocityX = node.PrevailingDraftDir.X * outflowVel;
        cell.FlowVelocityZ = node.PrevailingDraftDir.Z * outflowVel;
        cell.FlowVelocityY = -0.25f;
        cell.PressureHeadKPa = Math.Clamp(
            MathF.Max(cell.PressureHeadKPa, 2.5f + (node.CisternFill01 * 8.5f)),
            0.0f,
            1500.0f);
    }

    private static void EmitCondenserCausalFlux(
        in MoonstoneDewCondenserNode node,
        CausalFluxBus fluxBus,
        ulong tickIndex,
        ref float fluxAccum)
    {
        if (node.CisternOverflowLitersPerSec >= 0.08f)
        {
            fluxAccum += (0.5f + node.CisternOverflowLitersPerSec) * FixedDeltaTime;
            if (fluxAccum >= 0.25f)
            {
                fluxAccum -= 0.25f;
                Vector3 outfall = ComputeCisternOutfallPosition(in node);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    outfall,
                    Math.Clamp(0.45f + (node.CisternOverflowLitersPerSec * 0.65f), 0.4f, 6.0f),
                    5.5f,
                    tickIndex,
                    CausalFluxKind.HydrologyPressure,
                    SourcePillarId));
            }
        }
        else if (node.DripTrickleLitersPerSec >= 0.06f && (tickIndex % 20UL) == 0UL)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(
                node.Position,
                Math.Clamp(0.35f + (node.DripTrickleLitersPerSec * 0.8f), 0.35f, 3.0f),
                4.0f,
                tickIndex,
                CausalFluxKind.HydrologyPressure,
                SourcePillarId));
        }
    }
}
