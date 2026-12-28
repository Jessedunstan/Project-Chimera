using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and fault state of a <see cref="ThermoelectricPeltierNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum ThermoelectricPeltierStatus : byte
{
    Offline = 0,
    Nominal = 1,
    Condensing = 2,
    Frosting = 3,
    JouleSaturated = 4,
    ThermalRunaway = 5
}

/// <summary>
/// Unmanaged thermoelectric Peltier cooler module state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="ThermoelectricPeltierCoolerEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ThermoelectricPeltierNode
{
    public uint NodeId;
    public Vector3 Position;
    public float DriveCurrentAmps;
    public float TargetCurrentAmps;
    public float SeebeckCoeffVPerK;
    public float InternalResistanceOhm;
    public float ThermalConductanceWPerK;
    public float FinHeatsinkConductanceWPerK;
    public float ColdSideTempK;
    public float HotSideTempK;
    public float DeltaTempK;
    public float AmbientTempK;
    public float AmbientHumidity01;
    public float DewPointTempK;
    public float PeltierPumpingKw;
    public float JouleHeatKw;
    public float FourierBackConductionKw;
    public float ColdSideCoolingKw;
    public float ElectricalPowerKw;
    public float HotSideExhaustKw;
    public float Cop;
    public float CondensateRateLitersPerHour;
    public float CondensateLiters;
    public float FrostThicknessMm;
    public uint ThermalRunawayCount;
    public ThermoelectricPeltierStatus Status;
    public byte IsActive;
    public byte AutoDefrostEnabled;
    private byte _reserved;

    /// <summary>Cold-side plate temperature in Celsius.</summary>
    public readonly float ColdSideTempC => SimulationConstants.KelvinToCelsius(ColdSideTempK);

    /// <summary>Hot-side finned heatsink temperature in Celsius.</summary>
    public readonly float HotSideTempC => SimulationConstants.KelvinToCelsius(HotSideTempK);

    /// <summary>Local cavern dew-point temperature in Celsius.</summary>
    public readonly float DewPointTempC => SimulationConstants.KelvinToCelsius(DewPointTempK);

    /// <summary>True when liquid dew-point condensation is actively harvesting onto the cold plate.</summary>
    public readonly bool IsCondensing => Status == ThermoelectricPeltierStatus.Condensing || CondensateRateLitersPerHour > 0.001f;

    /// <summary>True when frost rime has accumulated on the cold-side fins.</summary>
    public readonly bool IsFrosting => Status == ThermoelectricPeltierStatus.Frosting || FrostThicknessMm >= 0.5f;

    /// <summary>True when the module has tripped due to hot-side thermal runaway / solder reflow risk.</summary>
    public readonly bool IsThermalRunaway => Status == ThermoelectricPeltierStatus.ThermalRunaway;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="ThermoelectricPeltierCoolerEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ThermoelectricPeltierSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int CondensingNodeCount;
    public int FrostingNodeCount;
    public int FaultedNodeCount;
    public float MeanColdSideTempK;
    public float MinColdSideTempK;
    public float MeanHotSideTempK;
    public float MaxHotSideTempK;
    public float TotalColdSideCoolingKw;
    public float TotalHotSideExhaustKw;
    public float TotalElectricalPowerKw;
    public float MeanCop;
    public float TotalCondensateLiters;
    public float TotalCondensateRateLitersPerHour;
    public float MeanFrostThicknessMm;
    public int CoupledVoxelsStepped;
    public int CoupledDfCellsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class ThermoelectricPeltierSnapshotBuffer
{
    public ThermoelectricPeltierSnapshotFrame Summary;
    public readonly ThermoelectricPeltierNode[] Nodes =
        new ThermoelectricPeltierNode[ThermoelectricPeltierCoolerEngine.MaxNodes];
    public int NodeCount;
    public float GlobalTargetCurrentAmps;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic solid-state thermoelectric Peltier cooler engine.
/// Models Seebeck/Peltier heat pumping (<c>Q_c = alpha * I * T_c - 0.5 * I^2 * R - K * dT</c>),
/// Joule heating, Fourier thermal back-conduction, cold-side dew-point condensation harvesting
/// (<see cref="ThermoelectricPeltierNode.CondensateLiters"/>), hot-side finned heatsink exhaust
/// heat rejection (<see cref="ThermoelectricPeltierNode.HotSideExhaustKw"/>) coupled to
/// <see cref="IVoxelVolume"/> and optional <see cref="DfThermodynamicsEngine"/>, plus bidirectional
/// <see cref="CausalFluxBus"/> thermal &amp; hydrology coupling.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class ThermoelectricPeltierCoolerEngine
{
    public const int MaxNodes = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const float DefaultTargetCurrentAmps = 18.0f;
    public const float MinCurrentAmps = 0.0f;
    public const float MaxCurrentAmps = 75.0f;

    // Bismuth telluride (Bi2Te3) multi-couple module bank parameters (ZT ~ 0.84 at 300 K)
    public const float DefaultSeebeckCoeffVPerK = 0.45f;
    public const float DefaultInternalResistanceOhm = 1.80f;
    public const float DefaultThermalConductanceWPerK = 40.0f;
    public const float DefaultFinHeatsinkConductanceWPerK = 85.0f;
    public const float ThermalRunawayTempK = 435.0f;
    public const float MaxFrostThicknessMm = 28.0f;
    public const float MaxCondensateLitersPerUnit = 500.0f;

    private const float AmbientCavernTempK = 293.15f;
    private const float DefaultHumidity01 = 0.52f;
    private const float CurrentRampRateAmpsPerSec = 45.0f;
    private const float ColdPlateHeatCapacityJPerK = 1400.0f;
    private const float HotSinkHeatCapacityJPerK = 2600.0f;
    private const float BaseColdPlateAirConductanceWPerK = 38.0f;
    private const float LatentHeatWaterKjPerKg = 2450.0f;
    private const int SampleRadiusVoxels = 1;
    private const int MaxPhaseTransitionsPerNodePerTick = 2;

    private readonly ContiguousBuffer<ThermoelectricPeltierNode> _nodes;
    private readonly float[] _coldPhaseEnergyAccumulatorKj;
    private readonly float[] _hotPhaseEnergyAccumulatorKj;

    private readonly ThermoelectricPeltierSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<ThermoelectricPeltierSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private float _globalTargetCurrentAmps;
    private uint _nextNodeId;
    private ThermoelectricPeltierSnapshotFrame _latestSnapshot;
    private CausalFluxBus? _fluxBus;
    private DfThermodynamicsEngine? _dfThermo;

    public ThermoelectricPeltierCoolerEngine()
    {
        _nodes = new ContiguousBuffer<ThermoelectricPeltierNode>(MaxNodes);
        _coldPhaseEnergyAccumulatorKj = new float[MaxNodes];
        _hotPhaseEnergyAccumulatorKj = new float[MaxNodes];

        _globalTargetCurrentAmps = DefaultTargetCurrentAmps;
        _nextNodeId = 1u;

        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].GlobalTargetCurrentAmps = _globalTargetCurrentAmps;
        _snapshotBuffer = new DoubleBufferedSnapshot<ThermoelectricPeltierSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodes.Count;
    public float GlobalTargetCurrentAmps => _globalTargetCurrentAmps;
    public ThermoelectricPeltierSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<ThermoelectricPeltierSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<ThermoelectricPeltierNode> Nodes => _nodes.AsReadOnlySpan();

    /// <summary>
    /// Computes net Peltier cold-side heat pumping power in Watts:
    /// <c>Q_c = alpha * I * T_c - 0.5 * I^2 * R - K * dT</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeColdSideCoolingWatts(
        float seebeckVPerK,
        float currentAmps,
        float coldTempK,
        float resistanceOhm,
        float conductanceWPerK,
        float deltaTempK)
    {
        if (!float.IsFinite(seebeckVPerK) ||
            !float.IsFinite(currentAmps) ||
            !float.IsFinite(coldTempK) ||
            !float.IsFinite(resistanceOhm) ||
            !float.IsFinite(conductanceWPerK) ||
            !float.IsFinite(deltaTempK))
        {
            return 0.0f;
        }

        float i = MathF.Max(0.0f, currentAmps);
        float peltierW = seebeckVPerK * i * coldTempK;
        float halfJouleW = 0.5f * i * i * resistanceOhm;
        float fourierBackW = conductanceWPerK * deltaTempK;
        return peltierW - halfJouleW - fourierBackW;
    }

    /// <summary>
    /// Computes hot-side heat generation rate in Watts:
    /// <c>Q_h = alpha * I * T_h + 0.5 * I^2 * R - K * dT</c>.
    /// Satisfies First Law energy balance <c>Q_h = Q_c + P_elec</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeHotSideHeatWatts(
        float seebeckVPerK,
        float currentAmps,
        float hotTempK,
        float resistanceOhm,
        float conductanceWPerK,
        float deltaTempK)
    {
        if (!float.IsFinite(seebeckVPerK) ||
            !float.IsFinite(currentAmps) ||
            !float.IsFinite(hotTempK) ||
            !float.IsFinite(resistanceOhm) ||
            !float.IsFinite(conductanceWPerK) ||
            !float.IsFinite(deltaTempK))
        {
            return 0.0f;
        }

        float i = MathF.Max(0.0f, currentAmps);
        float peltierW = seebeckVPerK * i * hotTempK;
        float halfJouleW = 0.5f * i * i * resistanceOhm;
        float fourierBackW = conductanceWPerK * deltaTempK;
        return peltierW + halfJouleW - fourierBackW;
    }

    /// <summary>
    /// Computes Magnus-Tetens dew-point temperature in Kelvin from ambient temperature and relative humidity [0.05..1.0].
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeDewPointTempK(float ambientTempK, float relativeHumidity01)
    {
        float safeTempK = float.IsFinite(ambientTempK) ? Math.Clamp(ambientTempK, 200.0f, 380.0f) : AmbientCavernTempK;
        float rh = float.IsFinite(relativeHumidity01) ? Math.Clamp(relativeHumidity01, 0.05f, 1.0f) : DefaultHumidity01;
        float tempC = SimulationConstants.KelvinToCelsius(safeTempK);
        float gamma = MathF.Log(rh) + ((17.625f * tempC) / (243.04f + tempC));
        float denom = MathF.Max(0.5f, 17.625f - gamma);
        float dewC = (243.04f * gamma) / denom;
        return Math.Clamp(SimulationConstants.CelsiusToKelvin(dewC), 190.0f, safeTempK);
    }

    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    public void AttachDfThermodynamics(DfThermodynamicsEngine? dfThermo)
    {
        _dfThermo = dfThermo;
    }

    /// <summary>
    /// Registers a solid-state thermoelectric Peltier cooler unit at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxNodes"/> is reached.
    /// </summary>
    public uint RegisterPeltierUnit(
        Vector3 position,
        float targetCurrentAmps = DefaultTargetCurrentAmps,
        float seebeckCoeffVPerK = DefaultSeebeckCoeffVPerK,
        float internalResistanceOhm = DefaultInternalResistanceOhm,
        float thermalConductanceWPerK = DefaultThermalConductanceWPerK,
        float finHeatsinkConductanceWPerK = DefaultFinHeatsinkConductanceWPerK,
        bool autoDefrostEnabled = true)
    {
        if (_nodes.Count >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        float safeCurrent = float.IsFinite(targetCurrentAmps)
            ? Math.Clamp(targetCurrentAmps, MinCurrentAmps, MaxCurrentAmps)
            : DefaultTargetCurrentAmps;

        float safeSeebeck = float.IsFinite(seebeckCoeffVPerK)
            ? Math.Clamp(seebeckCoeffVPerK, 0.05f, 2.5f)
            : DefaultSeebeckCoeffVPerK;

        float safeResistance = float.IsFinite(internalResistanceOhm)
            ? Math.Clamp(internalResistanceOhm, 0.1f, 20.0f)
            : DefaultInternalResistanceOhm;

        float safeCond = float.IsFinite(thermalConductanceWPerK)
            ? Math.Clamp(thermalConductanceWPerK, 2.0f, 300.0f)
            : DefaultThermalConductanceWPerK;

        float safeFinCond = float.IsFinite(finHeatsinkConductanceWPerK)
            ? Math.Clamp(finHeatsinkConductanceWPerK, 5.0f, 600.0f)
            : DefaultFinHeatsinkConductanceWPerK;

        uint id = _nextNodeId++;
        int slot = _nodes.Count;
        _coldPhaseEnergyAccumulatorKj[slot] = 0.0f;
        _hotPhaseEnergyAccumulatorKj[slot] = 0.0f;

        _nodes.Add(new ThermoelectricPeltierNode
        {
            NodeId = id,
            Position = safePos,
            DriveCurrentAmps = MathF.Min(safeCurrent, 6.0f),
            TargetCurrentAmps = safeCurrent,
            SeebeckCoeffVPerK = safeSeebeck,
            InternalResistanceOhm = safeResistance,
            ThermalConductanceWPerK = safeCond,
            FinHeatsinkConductanceWPerK = safeFinCond,
            ColdSideTempK = AmbientCavernTempK,
            HotSideTempK = AmbientCavernTempK,
            DeltaTempK = 0.0f,
            AmbientTempK = AmbientCavernTempK,
            AmbientHumidity01 = DefaultHumidity01,
            DewPointTempK = ComputeDewPointTempK(AmbientCavernTempK, DefaultHumidity01),
            PeltierPumpingKw = 0.0f,
            JouleHeatKw = 0.0f,
            FourierBackConductionKw = 0.0f,
            ColdSideCoolingKw = 0.0f,
            ElectricalPowerKw = 0.0f,
            HotSideExhaustKw = 0.0f,
            Cop = 0.0f,
            CondensateRateLitersPerHour = 0.0f,
            CondensateLiters = 0.0f,
            FrostThicknessMm = 0.0f,
            ThermalRunawayCount = 0u,
            Status = safeCurrent > 0.0f ? ThermoelectricPeltierStatus.Nominal : ThermoelectricPeltierStatus.Offline,
            IsActive = 1,
            AutoDefrostEnabled = autoDefrostEnabled ? (byte)1 : (byte)0
        });

        return id;
    }

    /// <summary>
    /// Sets the target drive current (Amps) across all active Peltier units.
    /// </summary>
    public void SetTargetCurrentAmps(float targetCurrentAmps)
    {
        if (!float.IsFinite(targetCurrentAmps))
        {
            return;
        }

        float clamped = Math.Clamp(targetCurrentAmps, MinCurrentAmps, MaxCurrentAmps);
        _globalTargetCurrentAmps = clamped;

        Span<ThermoelectricPeltierNode> nodes = _nodes.AsSpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive != 0)
            {
                nodes[i].TargetCurrentAmps = clamped;
            }
        }
    }

    /// <summary>
    /// Sets the target drive current (Amps) for a specific Peltier unit.
    /// </summary>
    public bool SetUnitTargetCurrentAmps(uint nodeId, float targetCurrentAmps)
    {
        if (!float.IsFinite(targetCurrentAmps))
        {
            return false;
        }

        Span<ThermoelectricPeltierNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].TargetCurrentAmps = Math.Clamp(targetCurrentAmps, MinCurrentAmps, MaxCurrentAmps);
        return true;
    }

    /// <summary>
    /// Harvests and drains accumulated dew-point condensate water (Liters) from <paramref name="nodeId"/>.
    /// </summary>
    public float CollectCondensate(uint nodeId)
    {
        Span<ThermoelectricPeltierNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return 0.0f;
        }

        float harvested = nodes[idx].CondensateLiters;
        nodes[idx].CondensateLiters = 0.0f;
        return harvested;
    }

    /// <summary>
    /// Harvests and drains accumulated dew-point condensate water (Liters) across all active units.
    /// </summary>
    public float CollectAllCondensate()
    {
        Span<ThermoelectricPeltierNode> nodes = _nodes.AsSpan();
        float total = 0.0f;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            total += nodes[i].CondensateLiters;
            nodes[i].CondensateLiters = 0.0f;
        }

        return total;
    }

    /// <summary>
    /// Defrosts cold-side fins, drains condensate, cools the heatsink back to safe range, and resets thermal runaway trips.
    /// </summary>
    public bool PurgeAndDefrostNode(uint nodeId)
    {
        Span<ThermoelectricPeltierNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        ref ThermoelectricPeltierNode node = ref nodes[idx];
        node.FrostThicknessMm = 0.0f;
        node.CondensateLiters = 0.0f;
        node.CondensateRateLitersPerHour = 0.0f;
        node.HotSideTempK = MathF.Min(node.HotSideTempK, MathF.Max(node.AmbientTempK + 8.0f, 305.0f));
        node.ColdSideTempK = MathF.Max(node.ColdSideTempK, 274.5f);
        node.DeltaTempK = node.HotSideTempK - node.ColdSideTempK;
        node.Status = node.TargetCurrentAmps > 0.05f ? ThermoelectricPeltierStatus.Nominal : ThermoelectricPeltierStatus.Offline;
        _coldPhaseEnergyAccumulatorKj[idx] = 0.0f;
        _hotPhaseEnergyAccumulatorKj[idx] = 0.0f;
        return true;
    }

    /// <summary>
    /// Defrosts, drains condensate, and resets thermal runaway faults across all active Peltier units.
    /// </summary>
    public int PurgeAndDefrostAll()
    {
        Span<ThermoelectricPeltierNode> nodes = _nodes.AsSpan();
        int purged = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            if (PurgeAndDefrostNode(nodes[i].NodeId))
            {
                purged++;
            }
        }

        return purged;
    }

    /// <summary>
    /// Looks up a Peltier node by <paramref name="nodeId"/> without heap allocations.
    /// </summary>
    public bool TryGetNode(uint nodeId, out ThermoelectricPeltierNode node)
    {
        ReadOnlySpan<ThermoelectricPeltierNode> nodes = _nodes.AsReadOnlySpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].NodeId == nodeId)
            {
                node = nodes[i];
                return true;
            }
        }

        node = default;
        return false;
    }

    /// <summary>
    /// Copies active Peltier nodes into <paramref name="destination"/> for lock-free snapshot publishing.
    /// </summary>
    public int CopyNodesTo(Span<ThermoelectricPeltierNode> destination)
    {
        ReadOnlySpan<ThermoelectricPeltierNode> nodes = _nodes.AsReadOnlySpan();
        int count = Math.Min(nodes.Length, destination.Length);
        nodes.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Reads the latest published <see cref="ThermoelectricPeltierSnapshotFrame"/> lock-free via <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public ThermoelectricPeltierSnapshotFrame ReadSnapshot() => _snapshotBuffer.Current.Summary;

    /// <summary>
    /// Attempts to read the latest published <see cref="ThermoelectricPeltierSnapshotFrame"/> lock-free.
    /// </summary>
    public bool TryGetSnapshot(out ThermoelectricPeltierSnapshotFrame frame)
    {
        ThermoelectricPeltierSnapshotBuffer current = _snapshotBuffer.Current;
        frame = current.Summary;
        return current.Initialized;
    }

    /// <summary>
    /// Clears all registered Peltier units and telemetry without freeing preallocated buffers.
    /// </summary>
    public void Reset()
    {
        _nodes.Clear();
        Array.Clear(_coldPhaseEnergyAccumulatorKj, 0, _coldPhaseEnergyAccumulatorKj.Length);
        Array.Clear(_hotPhaseEnergyAccumulatorKj, 0, _hotPhaseEnergyAccumulatorKj.Length);

        _nextNodeId = 1u;
        _latestSnapshot = default;
        PublishSnapshotLocked();
    }

    /// <summary>
    /// Advances all registered thermoelectric Peltier coolers by one deterministic 60 Hz tick,
    /// coupling with <paramref name="voxelVolume"/>, optional <paramref name="dfThermo"/>, and
    /// <paramref name="fluxBus"/>, and publishing an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// Zero steady-state heap allocations.
    /// </summary>
    public ThermoelectricPeltierSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        DfThermodynamicsEngine? dfThermo = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        dfThermo ??= _dfThermo;

        Span<ThermoelectricPeltierNode> nodes = _nodes.AsSpan();
        int len = nodes.Length;

        int activeCount = 0;
        int condensingCount = 0;
        int frostingCount = 0;
        int faultedCount = 0;
        int coupledVoxels = 0;
        int coupledDfCells = 0;

        float coldSumK = 0.0f;
        float minColdK = float.MaxValue;
        float hotSumK = 0.0f;
        float maxHotK = 0.0f;
        float totalColdCoolingKw = 0.0f;
        float totalHotExhaustKw = 0.0f;
        float totalElecPowerKw = 0.0f;
        float copSum = 0.0f;
        int copCount = 0;
        float totalCondensateL = 0.0f;
        float totalCondensateRateLph = 0.0f;
        float totalFrostMm = 0.0f;

        for (int i = 0; i < len; i++)
        {
            ref ThermoelectricPeltierNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }

            activeCount++;

            SampleVoxelEnvironment(
                in node,
                voxelVolume,
                out float envTempK,
                out float envHumidity01,
                out float envColdCouplingWPerK,
                out float envHotSinkFactor,
                out int voxelsSampled);
            coupledVoxels += voxelsSampled;

            if (fluxBus != null)
            {
                float thermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    envTempK = Math.Clamp(envTempK + MathF.Min(120.0f, thermalFlux * 8.5f), 200.0f, 1200.0f);
                }

                float hydroFlux = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (float.IsFinite(hydroFlux) && hydroFlux > 0.0f)
                {
                    envHumidity01 = Math.Clamp(envHumidity01 + MathF.Min(0.45f, hydroFlux * 0.12f), 0.05f, 1.0f);
                }
            }

            node.AmbientTempK = envTempK;
            node.AmbientHumidity01 = envHumidity01;
            node.DewPointTempK = ComputeDewPointTempK(envTempK, envHumidity01);

            // Faulted units trip drive current to zero and passively cool toward ambient
            if (node.IsThermalRunaway)
            {
                node.DriveCurrentAmps = 0.0f;
                node.PeltierPumpingKw = 0.0f;
                node.JouleHeatKw = 0.0f;
                node.ColdSideCoolingKw = 0.0f;
                node.ElectricalPowerKw = 0.0f;
                node.Cop = 0.0f;
                node.CondensateRateLitersPerHour = 0.0f;

                float faultDeltaT = node.HotSideTempK - node.ColdSideTempK;
                float backW = node.ThermalConductanceWPerK * faultDeltaT;
                node.FourierBackConductionKw = backW * 0.001f;

                float passiveRejectW = node.FinHeatsinkConductanceWPerK * envHotSinkFactor * (node.HotSideTempK - envTempK);
                node.HotSideExhaustKw = MathF.Max(0.0f, passiveRejectW * 0.001f);

                float passiveColdW = BaseColdPlateAirConductanceWPerK * (envTempK - node.ColdSideTempK);
                node.ColdSideTempK = Math.Clamp(
                    node.ColdSideTempK + (((passiveColdW + backW) / ColdPlateHeatCapacityJPerK) * FixedDeltaTime),
                    170.0f,
                    900.0f);
                node.HotSideTempK = Math.Clamp(
                    node.HotSideTempK + (((-passiveRejectW - backW) / HotSinkHeatCapacityJPerK) * FixedDeltaTime),
                    170.0f,
                    900.0f);
                node.DeltaTempK = node.HotSideTempK - node.ColdSideTempK;
            }
            else
            {
                // Auto-defrost pulse when frost accumulates heavily on cold fins
                bool defrosting = node.AutoDefrostEnabled != 0 && node.FrostThicknessMm >= 12.0f;
                float commandedCurrent = defrosting ? 0.0f : node.TargetCurrentAmps;

                float maxCurrentStep = CurrentRampRateAmpsPerSec * FixedDeltaTime;
                float currentDiff = commandedCurrent - node.DriveCurrentAmps;
                if (MathF.Abs(currentDiff) <= maxCurrentStep)
                {
                    node.DriveCurrentAmps = commandedCurrent;
                }
                else
                {
                    node.DriveCurrentAmps += MathF.Sign(currentDiff) * maxCurrentStep;
                }

                float iAmps = Math.Clamp(node.DriveCurrentAmps, MinCurrentAmps, MaxCurrentAmps);
                float deltaT = node.HotSideTempK - node.ColdSideTempK;
                node.DeltaTempK = deltaT;

                // Seebeck / Peltier thermodynamics:
                // Q_c = alpha * I * T_c - 0.5 * I^2 * R - K * dT
                // Q_h = alpha * I * T_h + 0.5 * I^2 * R - K * dT
                // P_elec = alpha * I * dT + I^2 * R
                float peltierColdW = node.SeebeckCoeffVPerK * iAmps * node.ColdSideTempK;
                float jouleTotalW = iAmps * iAmps * node.InternalResistanceOhm;
                float halfJouleW = 0.5f * jouleTotalW;
                float fourierBackW = node.ThermalConductanceWPerK * deltaT;

                float qcWatts = peltierColdW - halfJouleW - fourierBackW;
                float qhWatts = ComputeHotSideHeatWatts(
                    node.SeebeckCoeffVPerK,
                    iAmps,
                    node.HotSideTempK,
                    node.InternalResistanceOhm,
                    node.ThermalConductanceWPerK,
                    deltaT);
                float pElecWatts = (node.SeebeckCoeffVPerK * iAmps * deltaT) + jouleTotalW;
                pElecWatts = MathF.Max(0.0f, pElecWatts);

                node.PeltierPumpingKw = peltierColdW * 0.001f;
                node.JouleHeatKw = jouleTotalW * 0.001f;
                node.FourierBackConductionKw = fourierBackW * 0.001f;
                node.ColdSideCoolingKw = qcWatts * 0.001f;
                node.ElectricalPowerKw = pElecWatts * 0.001f;
                node.Cop = pElecWatts > 1.0f ? Math.Clamp(qcWatts / pElecWatts, -4.0f, 8.0f) : 0.0f;

                // Frost rime insulates cold fin airflow slightly
                float frostInsulFactor = 1.0f - Math.Clamp(node.FrostThicknessMm / (MaxFrostThicknessMm * 1.4f), 0.0f, 0.65f);
                float effectiveColdConductanceWPerK = (BaseColdPlateAirConductanceWPerK + envColdCouplingWPerK) * frostInsulFactor;
                float ambientColdLoadW = effectiveColdConductanceWPerK * (envTempK - node.ColdSideTempK);

                // Dew-point condensation & frost rime physics on cold plate
                float latentLoadW = 0.0f;
                float condensateRateLph = 0.0f;
                if (node.ColdSideTempK < node.DewPointTempK - 0.15f)
                {
                    float subDewK = node.DewPointTempK - node.ColdSideTempK;
                    if (node.ColdSideTempK > 273.15f)
                    {
                        // Liquid dew-point condensation harvesting
                        float kgPerSec = Math.Clamp(subDewK * envHumidity01 * 0.00018f * frostInsulFactor, 0.0f, 0.006f);
                        condensateRateLph = kgPerSec * 3600.0f;
                        latentLoadW = kgPerSec * LatentHeatWaterKjPerKg * 1000.0f;
                        node.CondensateLiters = MathF.Min(
                            MaxCondensateLitersPerUnit,
                            node.CondensateLiters + (kgPerSec * FixedDeltaTime));
                        node.FrostThicknessMm = MathF.Max(0.0f, node.FrostThicknessMm - (0.35f * FixedDeltaTime));
                    }
                    else
                    {
                        // Sub-freezing frost rime deposition on cold-side fins
                        float frostGrowthMmPerSec = Math.Clamp(subDewK * envHumidity01 * 0.032f, 0.0f, 0.45f);
                        node.FrostThicknessMm = Math.Clamp(
                            node.FrostThicknessMm + (frostGrowthMmPerSec * FixedDeltaTime),
                            0.0f,
                            MaxFrostThicknessMm);
                        latentLoadW = frostGrowthMmPerSec * 12.0f;
                    }
                }
                else if (node.ColdSideTempK > 274.0f && node.FrostThicknessMm > 0.0f)
                {
                    float meltMmPerSec = 0.45f + MathF.Max(0.0f, node.ColdSideTempK - 274.0f) * 0.06f;
                    float meltedMm = MathF.Min(node.FrostThicknessMm, meltMmPerSec * FixedDeltaTime);
                    node.FrostThicknessMm -= meltedMm;
                    node.CondensateLiters = MathF.Min(MaxCondensateLitersPerUnit, node.CondensateLiters + (meltedMm * 0.025f));
                }

                node.CondensateRateLitersPerHour = condensateRateLph;

                // Hot-side finned heatsink exhaust heat rejection to cavern air / voxel strata
                float finRejectionW = node.FinHeatsinkConductanceWPerK * envHotSinkFactor * (node.HotSideTempK - envTempK);
                node.HotSideExhaustKw = MathF.Max(0.0f, finRejectionW * 0.001f);

                // Integrate Cold & Hot junction temperatures
                float netColdW = ambientColdLoadW + latentLoadW - qcWatts;
                float netHotW = qhWatts - finRejectionW;

                node.ColdSideTempK = Math.Clamp(
                    node.ColdSideTempK + ((netColdW / ColdPlateHeatCapacityJPerK) * FixedDeltaTime),
                    170.0f,
                    900.0f);
                node.HotSideTempK = Math.Clamp(
                    node.HotSideTempK + ((netHotW / HotSinkHeatCapacityJPerK) * FixedDeltaTime),
                    170.0f,
                    900.0f);
                node.DeltaTempK = node.HotSideTempK - node.ColdSideTempK;

                // Couple thermal sink/source directly to IVoxelVolume & optional DfThermodynamicsEngine
                CoupleWithVoxelVolume(
                    in node,
                    ref _coldPhaseEnergyAccumulatorKj[i],
                    ref _hotPhaseEnergyAccumulatorKj[i],
                    microTickIndex,
                    voxelVolume);

                if (dfThermo != null)
                {
                    coupledDfCells += CoupleWithDfThermodynamics(in node, dfThermo);
                }

                if (fluxBus != null && node.HotSideExhaustKw >= 0.35f && (microTickIndex % 10UL) == 0UL)
                {
                    float exhaustMag = Math.Clamp(node.HotSideExhaustKw * 0.45f, 0.25f, 6.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        exhaustMag,
                        5.5f,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        sourcePillarId: 12));
                }

                // Operational status evaluation
                if (node.HotSideTempK >= ThermalRunawayTempK)
                {
                    node.Status = ThermoelectricPeltierStatus.ThermalRunaway;
                    node.ThermalRunawayCount++;
                    node.DriveCurrentAmps = 0.0f;

                    if (fluxBus != null)
                    {
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            7.5f,
                            7.5f,
                            microTickIndex,
                            CausalFluxKind.Thermal,
                            sourcePillarId: 12));
                    }
                }
                else if (node.DriveCurrentAmps <= 0.05f && node.TargetCurrentAmps <= 0.05f)
                {
                    node.Status = ThermoelectricPeltierStatus.Offline;
                }
                else if (iAmps > 1.0f && node.ColdSideCoolingKw < 0.0f)
                {
                    // Joule I^2*R + Fourier K*dT overwhelmed Peltier alpha*I*Tc pumping
                    node.Status = ThermoelectricPeltierStatus.JouleSaturated;
                }
                else if (node.FrostThicknessMm >= 1.5f)
                {
                    node.Status = ThermoelectricPeltierStatus.Frosting;
                }
                else if (node.CondensateRateLitersPerHour > 0.02f)
                {
                    node.Status = ThermoelectricPeltierStatus.Condensing;
                }
                else
                {
                    node.Status = ThermoelectricPeltierStatus.Nominal;
                }
            }

            // Telemetry aggregation
            if (node.Status == ThermoelectricPeltierStatus.Condensing) condensingCount++;
            if (node.Status == ThermoelectricPeltierStatus.Frosting) frostingCount++;
            if (node.IsThermalRunaway || node.Status == ThermoelectricPeltierStatus.JouleSaturated) faultedCount++;

            coldSumK += node.ColdSideTempK;
            if (node.ColdSideTempK < minColdK) minColdK = node.ColdSideTempK;
            hotSumK += node.HotSideTempK;
            if (node.HotSideTempK > maxHotK) maxHotK = node.HotSideTempK;

            totalColdCoolingKw += node.ColdSideCoolingKw;
            totalHotExhaustKw += node.HotSideExhaustKw;
            totalElecPowerKw += node.ElectricalPowerKw;
            if (node.ElectricalPowerKw > 0.001f)
            {
                copSum += node.Cop;
                copCount++;
            }
            totalCondensateL += node.CondensateLiters;
            totalCondensateRateLph += node.CondensateRateLitersPerHour;
            totalFrostMm += node.FrostThicknessMm;
        }

        _latestSnapshot = new ThermoelectricPeltierSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            CondensingNodeCount = condensingCount,
            FrostingNodeCount = frostingCount,
            FaultedNodeCount = faultedCount,
            MeanColdSideTempK = activeCount > 0 ? coldSumK / activeCount : AmbientCavernTempK,
            MinColdSideTempK = activeCount > 0 ? minColdK : AmbientCavernTempK,
            MeanHotSideTempK = activeCount > 0 ? hotSumK / activeCount : AmbientCavernTempK,
            MaxHotSideTempK = activeCount > 0 ? maxHotK : AmbientCavernTempK,
            TotalColdSideCoolingKw = totalColdCoolingKw,
            TotalHotSideExhaustKw = totalHotExhaustKw,
            TotalElectricalPowerKw = totalElecPowerKw,
            MeanCop = copCount > 0 ? copSum / copCount : 0.0f,
            TotalCondensateLiters = totalCondensateL,
            TotalCondensateRateLitersPerHour = totalCondensateRateLph,
            MeanFrostThicknessMm = activeCount > 0 ? totalFrostMm / activeCount : 0.0f,
            CoupledVoxelsStepped = coupledVoxels,
            CoupledDfCellsStepped = coupledDfCells
        };

        PublishSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        ThermoelectricPeltierSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.GlobalTargetCurrentAmps = _globalTargetCurrentAmps;
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindIndexById(ReadOnlySpan<ThermoelectricPeltierNode> nodes, uint nodeId)
    {
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].NodeId == nodeId)
            {
                return i;
            }
        }

        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleVoxelEnvironment(
        in ThermoelectricPeltierNode node,
        IVoxelVolume? voxelVolume,
        out float envTempK,
        out float envHumidity01,
        out float envColdCouplingWPerK,
        out float envHotSinkFactor,
        out int voxelsSampled)
    {
        if (voxelVolume == null)
        {
            envTempK = AmbientCavernTempK;
            envHumidity01 = DefaultHumidity01;
            envColdCouplingWPerK = 14.0f;
            envHotSinkFactor = 1.0f;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int count = 0;
        int airCount = 0;
        int waterCount = 0;
        int magmaCount = 0;
        int iceCount = 0;
        float tempSumK = 0.0f;
        float moistureSum = 0.0f;

        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    Voxel v = voxelVolume.GetVoxel(cx + dx, cy + dy, cz + dz);
                    count++;

                    float vt = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                    tempSumK += vt;
                    moistureSum += v.Sliders.MoistureSlider;

                    if (v.IsAir)
                    {
                        airCount++;
                    }
                    else if (v.Material == MaterialId.LiquidWater)
                    {
                        waterCount++;
                        moistureSum += 1.0f;
                    }
                    else if (v.Material == MaterialId.LiquidMagma)
                    {
                        magmaCount++;
                    }
                    else if (v.Material == MaterialId.SolidIce || v.Material == MaterialId.SolidSnow)
                    {
                        iceCount++;
                        moistureSum += 0.35f;
                    }
                }
            }
        }

        voxelsSampled = count;
        envTempK = count > 0 ? tempSumK / count : AmbientCavernTempK;
        envHumidity01 = count > 0 ? Math.Clamp((moistureSum / count) + 0.25f, 0.12f, 1.0f) : DefaultHumidity01;
        envColdCouplingWPerK = 10.0f + (waterCount * 16.0f) + (magmaCount * 45.0f) + (iceCount * 8.0f);

        // Buried heatsinks with little open air lose convective fin rejection efficiency
        float airFraction = count > 0 ? airCount / (float)count : 0.5f;
        envHotSinkFactor = Math.Clamp(0.30f + (airFraction * 0.95f) + (waterCount * 0.25f), 0.25f, 1.60f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CoupleWithVoxelVolume(
        in ThermoelectricPeltierNode node,
        ref float coldPhaseEnergyAccumulatorKj,
        ref float hotPhaseEnergyAccumulatorKj,
        ulong microTickIndex,
        IVoxelVolume? voxelVolume)
    {
        if (voxelVolume == null || (microTickIndex % 6UL) != 0UL)
        {
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        // Cold plate sits on the lower/north (-Z) face; hot finned heatsink exhausts upward/south (+Y/+Z)
        int coldTransitions = 0;
        if (node.ColdSideCoolingKw > 0.05f && node.ColdSideTempK < 276.0f)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                Voxel v = voxelVolume.GetVoxel(cx + dx, cy, cz - 1);
                if (v.Material == MaterialId.LiquidWater)
                {
                    float deltaT = MathF.Max(0.0f, v.TemperatureK - node.ColdSideTempK);
                    coldPhaseEnergyAccumulatorKj += node.ColdSideCoolingKw * 0.10f;
                    ushort cooledK = (ushort)Math.Clamp((int)MathF.Floor(v.TemperatureK - MathF.Max(1.0f, deltaT * 0.08f)), 240, 373);
                    if (cooledK < v.TemperatureK)
                    {
                        voxelVolume.SetVoxel(cx + dx, cy, cz - 1, new Voxel(
                            v.Material, cooledK, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders));
                    }

                    if (coldTransitions < MaxPhaseTransitionsPerNodePerTick &&
                        node.ColdSideTempK <= 270.0f &&
                        (v.TemperatureK <= 273.15f || coldPhaseEnergyAccumulatorKj >= 1.25f))
                    {
                        ushort iceK = (ushort)Math.Clamp((int)MathF.Round(MathF.Min(271.0f, MathF.Max(235.0f, node.ColdSideTempK + 5.0f))), 220, 272);
                        if (voxelVolume.SetVoxel(cx + dx, cy, cz - 1, Voxel.CreateSolid(MaterialId.SolidIce, iceK)))
                        {
                            coldTransitions++;
                            coldPhaseEnergyAccumulatorKj = MathF.Max(0.0f, coldPhaseEnergyAccumulatorKj - 1.25f);
                        }
                    }
                }
            }
        }

        // Hot-side exhaust warms adjacent (+Z / +Y) ice/water/air strata
        int hotTransitions = 0;
        if (node.HotSideExhaustKw > 0.15f && node.HotSideTempK > 295.0f)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                Voxel v = voxelVolume.GetVoxel(cx + dx, cy + 1, cz + 1);
                if (v.Material == MaterialId.SolidIce || v.Material == MaterialId.SolidSnow)
                {
                    hotPhaseEnergyAccumulatorKj += node.HotSideExhaustKw * 0.10f;
                    ushort warmedK = (ushort)Math.Clamp(v.TemperatureK + 2, 220, 380);
                    if (hotTransitions < MaxPhaseTransitionsPerNodePerTick &&
                        (warmedK >= 274 || hotPhaseEnergyAccumulatorKj >= 1.40f))
                    {
                        if (voxelVolume.SetVoxel(cx + dx, cy + 1, cz + 1, new Voxel(
                            MaterialId.LiquidWater,
                            276,
                            0,
                            VoxelFlags.Fluid | VoxelFlags.Transparent,
                            0,
                            180,
                            v.Sliders)))
                        {
                            hotTransitions++;
                            hotPhaseEnergyAccumulatorKj = MathF.Max(0.0f, hotPhaseEnergyAccumulatorKj - 1.40f);
                        }
                    }
                    else if (warmedK > v.TemperatureK)
                    {
                        voxelVolume.SetVoxel(cx + dx, cy + 1, cz + 1, new Voxel(
                            v.Material, warmedK, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders));
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CoupleWithDfThermodynamics(in ThermoelectricPeltierNode node, DfThermodynamicsEngine dfThermo)
    {
        if (dfThermo.SizeX <= 0 || dfThermo.SizeY <= 0 || dfThermo.SizeZ <= 0)
        {
            return 0;
        }

        int gx = PositiveMod((int)MathF.Floor(node.Position.X), dfThermo.SizeX);
        int gy = Math.Clamp((int)MathF.Floor(node.Position.Y), 0, dfThermo.SizeY - 1);
        int gz = PositiveMod((int)MathF.Floor(node.Position.Z), dfThermo.SizeZ);

        int touched = 0;

        // Hot-side exhaust heat rejection into the hot-side DfThermalCell
        ref DfThermalCell hotCell = ref dfThermo.GetCell(gx, gy, gz);
        if (!hotCell.IsInsulated && node.HotSideExhaustKw > 0.0f)
        {
            float heatCap = MathF.Max(100.0f, hotCell.SpecificHeat);
            float dUristHot = (node.HotSideExhaustKw * 1000.0f * FixedDeltaTime * 1.8f) / heatCap;
            hotCell.TemperatureUrist = Math.Clamp(hotCell.TemperatureUrist + dUristHot, 5000.0f, 35000.0f);
            touched++;
        }

        // Cold-side heat pumping out of adjacent cold-side DfThermalCell (or same cell if 1x1x1)
        int coldZ = dfThermo.SizeZ > 1 ? PositiveMod(gz - 1, dfThermo.SizeZ) : gz;
        ref DfThermalCell coldCell = ref dfThermo.GetCell(gx, gy, coldZ);
        if (!coldCell.IsInsulated && node.ColdSideCoolingKw > 0.0f)
        {
            float heatCap = MathF.Max(100.0f, coldCell.SpecificHeat);
            float dUristCold = (node.ColdSideCoolingKw * 1000.0f * FixedDeltaTime * 1.8f) / heatCap;
            coldCell.TemperatureUrist = Math.Clamp(coldCell.TemperatureUrist - dUristCold, 5000.0f, 35000.0f);
            touched++;
        }

        return touched;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int PositiveMod(int value, int modulus)
    {
        int r = value % modulus;
        return r < 0 ? r + modulus : r;
    }
}
