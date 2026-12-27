using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and fault state of an <see cref="ElectrostaticPrecipitatorNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum ElectrostaticPrecipitatorStatus : byte
{
    Offline = 0,
    Nominal = 1,
    Rapping = 2,
    PlateSaturated = 3,
    ArcOverFault = 4,
    HopperFull = 5
}

/// <summary>
/// Unmanaged electrostatic dust precipitator (ESP) unit state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="ElectrostaticDustPrecipitatorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ElectrostaticPrecipitatorNode
{
    public uint NodeId;
    public Vector3 Position;
    public float TargetVoltageKv;
    public float CoronaVoltageKv;
    public float CoronaOnsetKv;
    public float SparkOverVoltageKv;
    public float CoronaCurrentMa;
    public float AirflowM3PerSec;
    public float PlateAreaM2;
    public float EffectivePlateAreaM2;
    public float MigrationVelocityMps;
    public float CollectionEfficiency01;
    public float AmbientDustMgM3;
    public float AmbientAshMgM3;
    public float AmbientSporeMgM3;
    public float InletParticulateMgM3;
    public float OutletParticulateMgM3;
    public float CaptureRateMgPerSec;
    public float PlateDustLoadKg;
    public float PlateCapacityKg;
    public float PlateSaturation01;
    public float HopperDustMassKg;
    public float HopperCapacityKg;
    public float OzoneProductionMgPerSec;
    public float LocalOzonePpm;
    public float PowerDrawKw;
    public float EnvTempK;
    public float EnvMoisture01;
    public int RappingTicksRemaining;
    public uint RapCycleCount;
    public uint ArcOverCount;
    public ElectrostaticPrecipitatorStatus Status;
    public byte IsActive;
    public byte AutoRappingEnabled;
    private byte _reserved;

    /// <summary>True when the unit is tripped on a high-voltage dielectric arc-over fault.</summary>
    public readonly bool IsArcOverFault => Status == ElectrostaticPrecipitatorStatus.ArcOverFault;

    /// <summary>True when the collector plate rapping / discharge cleaning cycle is active.</summary>
    public readonly bool IsRapping => Status == ElectrostaticPrecipitatorStatus.Rapping || RappingTicksRemaining > 0;

    /// <summary>Normalized mineral dust hopper fill fraction [0.0..1.0].</summary>
    public readonly float HopperFill01 =>
        HopperCapacityKg > 0.0f ? Math.Clamp(HopperDustMassKg / HopperCapacityKg, 0.0f, 1.0f) : 0.0f;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="ElectrostaticDustPrecipitatorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ElectrostaticPrecipitatorSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int RappingNodeCount;
    public int FaultedNodeCount;
    public int HopperFullCount;
    public float MeanCoronaVoltageKv;
    public float TotalCoronaCurrentMa;
    public float MeanCollectionEfficiency01;
    public float MeanInletParticulateMgM3;
    public float MeanOutletParticulateMgM3;
    public float TotalCaptureRateMgPerSec;
    public float TotalHopperDustMassKg;
    public float MeanPlateSaturation01;
    public float TotalOzoneProductionMgPerSec;
    public float PeakOzonePpm;
    public float TotalPowerDrawKw;
    public uint TotalRapCycles;
    public uint TotalArcOverEvents;
    public int CoupledVoxelsStepped;
    public int ScrubbedVoxelsCount;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class ElectrostaticPrecipitatorSnapshotBuffer
{
    public ElectrostaticPrecipitatorSnapshotFrame Summary;
    public readonly ElectrostaticPrecipitatorNode[] Nodes =
        new ElectrostaticPrecipitatorNode[ElectrostaticDustPrecipitatorEngine.MaxNodes];
    public int NodeCount;
    public float GlobalTargetVoltageKv;
    public float AmbientDustOverrideMgM3;
    public float AmbientAshOverrideMgM3;
    public float AmbientSporeOverrideMgM3;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic industrial electrostatic dust precipitator (ESP) simulation engine.
/// Models Peek's law corona-discharge ionization, Townsend current-voltage curve, Deutsch-Anderson
/// particulate dust/ash/spore collection efficiency coupled to <see cref="IVoxelVolume"/> air &amp; mineral
/// strata, collector plate dust-cake saturation with automated rapping/discharge cleaning into mineral hoppers,
/// ozone byproduct generation, dielectric spark-over fault trips, and induced-draft + HV TR power draw.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class ElectrostaticDustPrecipitatorEngine
{
    public const int MaxNodes = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const float DefaultTargetVoltageKv = 48.0f;
    public const float MinTargetVoltageKv = 0.0f;
    public const float MaxTargetVoltageKv = 95.0f;
    public const float DefaultAirflowM3PerSec = 4.5f;
    public const float DefaultPlateAreaM2 = 36.0f;
    public const float DefaultPlateCapacityKg = 0.50f;
    public const float DefaultHopperCapacityKg = 25.0f;
    public const float AutoRapSaturationThreshold01 = 0.85f;
    public const int RapDurationTicks = 90;

    private const float AmbientCavernTempK = 293.15f;
    private const float VoltageRampRateKvPerSec = 65.0f;
    private const float TransformerEfficiency = 0.86f;
    private const float FanSpecificPowerKwPerM3S = 0.35f;
    private const float RappingSolenoidPowerKw = 1.20f;
    private const float DefaultBaselineDustMgM3 = 18.0f;
    private const float DefaultBaselineAshMgM3 = 4.0f;
    private const float DefaultBaselineSporeMgM3 = 3.0f;
    private const int SampleRadiusVoxels = 1;
    private const int MaxScrubbedVoxelsPerNodePerTick = 2;

    private readonly ContiguousBuffer<ElectrostaticPrecipitatorNode> _nodes;
    private readonly ElectrostaticPrecipitatorSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<ElectrostaticPrecipitatorSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private float _globalTargetVoltageKv;
    private float _ambientDustBaselineMgM3;
    private float _ambientAshBaselineMgM3;
    private float _ambientSporeBaselineMgM3;
    private uint _nextNodeId;
    private ElectrostaticPrecipitatorSnapshotFrame _latestSnapshot;

    public ElectrostaticDustPrecipitatorEngine()
    {
        _nodes = new ContiguousBuffer<ElectrostaticPrecipitatorNode>(MaxNodes);
        _globalTargetVoltageKv = DefaultTargetVoltageKv;
        _ambientDustBaselineMgM3 = DefaultBaselineDustMgM3;
        _ambientAshBaselineMgM3 = DefaultBaselineAshMgM3;
        _ambientSporeBaselineMgM3 = DefaultBaselineSporeMgM3;
        _nextNodeId = 1u;

        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].GlobalTargetVoltageKv = _globalTargetVoltageKv;
        _snapshotBuffers[0].AmbientDustOverrideMgM3 = _ambientDustBaselineMgM3;
        _snapshotBuffers[0].AmbientAshOverrideMgM3 = _ambientAshBaselineMgM3;
        _snapshotBuffers[0].AmbientSporeOverrideMgM3 = _ambientSporeBaselineMgM3;
        _snapshotBuffer = new DoubleBufferedSnapshot<ElectrostaticPrecipitatorSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodes.Count;
    public float GlobalTargetVoltageKv => _globalTargetVoltageKv;
    public float AmbientDustBaselineMgM3 => _ambientDustBaselineMgM3;
    public float AmbientAshBaselineMgM3 => _ambientAshBaselineMgM3;
    public float AmbientSporeBaselineMgM3 => _ambientSporeBaselineMgM3;
    public ElectrostaticPrecipitatorSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<ElectrostaticPrecipitatorSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<ElectrostaticPrecipitatorNode> Nodes => _nodes.AsReadOnlySpan();

    /// <summary>
    /// Computes Deutsch-Anderson fractional collection efficiency <c>1 - exp(-w * A / Q)</c>
    /// clamped to [0, 0.999]. Guards non-finite and non-positive inputs.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeDeutschAndersonEfficiency(
        float migrationVelocityMps,
        float effectivePlateAreaM2,
        float airflowM3PerSec)
    {
        if (!float.IsFinite(migrationVelocityMps) ||
            !float.IsFinite(effectivePlateAreaM2) ||
            !float.IsFinite(airflowM3PerSec) ||
            migrationVelocityMps <= 0.0f ||
            effectivePlateAreaM2 <= 0.0f)
        {
            return 0.0f;
        }

        float safeQ = MathF.Max(0.10f, airflowM3PerSec);
        float exponent = (migrationVelocityMps * effectivePlateAreaM2) / safeQ;
        return Math.Clamp(1.0f - MathF.Exp(-exponent), 0.0f, 0.999f);
    }

    /// <summary>
    /// Registers an electrostatic dust precipitator unit at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxNodes"/> is reached.
    /// </summary>
    public uint RegisterPrecipitator(
        Vector3 position,
        float targetVoltageKv = DefaultTargetVoltageKv,
        float airflowM3PerSec = DefaultAirflowM3PerSec,
        float plateAreaM2 = DefaultPlateAreaM2,
        bool autoRappingEnabled = true,
        float plateCapacityKg = DefaultPlateCapacityKg,
        float hopperCapacityKg = DefaultHopperCapacityKg)
    {
        if (_nodes.Count >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        float safeVoltageKv = float.IsFinite(targetVoltageKv)
            ? Math.Clamp(targetVoltageKv, MinTargetVoltageKv, MaxTargetVoltageKv)
            : DefaultTargetVoltageKv;

        float safeAirflow = float.IsFinite(airflowM3PerSec)
            ? Math.Clamp(airflowM3PerSec, 0.25f, 40.0f)
            : DefaultAirflowM3PerSec;

        float safePlateArea = float.IsFinite(plateAreaM2)
            ? Math.Clamp(plateAreaM2, 4.0f, 200.0f)
            : DefaultPlateAreaM2;

        float safePlateCap = float.IsFinite(plateCapacityKg)
            ? Math.Clamp(plateCapacityKg, 0.05f, 50.0f)
            : DefaultPlateCapacityKg;

        float safeHopperCap = float.IsFinite(hopperCapacityKg)
            ? Math.Clamp(hopperCapacityKg, 0.5f, 500.0f)
            : DefaultHopperCapacityKg;

        uint id = _nextNodeId++;
        _nodes.Add(new ElectrostaticPrecipitatorNode
        {
            NodeId = id,
            Position = safePos,
            TargetVoltageKv = safeVoltageKv,
            CoronaVoltageKv = MathF.Min(safeVoltageKv, 12.0f),
            CoronaOnsetKv = 18.0f,
            SparkOverVoltageKv = 72.0f,
            CoronaCurrentMa = 0.0f,
            AirflowM3PerSec = safeAirflow,
            PlateAreaM2 = safePlateArea,
            EffectivePlateAreaM2 = safePlateArea,
            MigrationVelocityMps = 0.0f,
            CollectionEfficiency01 = 0.0f,
            AmbientDustMgM3 = _ambientDustBaselineMgM3,
            AmbientAshMgM3 = _ambientAshBaselineMgM3,
            AmbientSporeMgM3 = _ambientSporeBaselineMgM3,
            InletParticulateMgM3 = _ambientDustBaselineMgM3 + _ambientAshBaselineMgM3 + _ambientSporeBaselineMgM3,
            OutletParticulateMgM3 = _ambientDustBaselineMgM3 + _ambientAshBaselineMgM3 + _ambientSporeBaselineMgM3,
            CaptureRateMgPerSec = 0.0f,
            PlateDustLoadKg = 0.0f,
            PlateCapacityKg = safePlateCap,
            PlateSaturation01 = 0.0f,
            HopperDustMassKg = 0.0f,
            HopperCapacityKg = safeHopperCap,
            OzoneProductionMgPerSec = 0.0f,
            LocalOzonePpm = 0.0f,
            PowerDrawKw = 0.0f,
            EnvTempK = AmbientCavernTempK,
            EnvMoisture01 = 0.30f,
            RappingTicksRemaining = 0,
            RapCycleCount = 0u,
            ArcOverCount = 0u,
            Status = safeVoltageKv > 0.0f ? ElectrostaticPrecipitatorStatus.Nominal : ElectrostaticPrecipitatorStatus.Offline,
            IsActive = 1,
            AutoRappingEnabled = autoRappingEnabled ? (byte)1 : (byte)0
        });

        return id;
    }

    /// <summary>
    /// Sets the target corona voltage (kV) across all active precipitator units.
    /// </summary>
    public void SetTargetVoltageKv(float targetVoltageKv)
    {
        if (!float.IsFinite(targetVoltageKv))
        {
            return;
        }

        float clamped = Math.Clamp(targetVoltageKv, MinTargetVoltageKv, MaxTargetVoltageKv);
        _globalTargetVoltageKv = clamped;

        Span<ElectrostaticPrecipitatorNode> nodes = _nodes.AsSpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive != 0)
            {
                nodes[i].TargetVoltageKv = clamped;
            }
        }
    }

    /// <summary>
    /// Sets the target corona voltage (kV) for a specific precipitator unit.
    /// </summary>
    public bool SetUnitTargetVoltageKv(uint nodeId, float targetVoltageKv)
    {
        if (!float.IsFinite(targetVoltageKv))
        {
            return false;
        }

        Span<ElectrostaticPrecipitatorNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].TargetVoltageKv = Math.Clamp(targetVoltageKv, MinTargetVoltageKv, MaxTargetVoltageKv);
        return true;
    }

    /// <summary>
    /// Configures baseline ambient particulate concentrations (mg/m^3) for cavern air entering precipitators.
    /// </summary>
    public void SetAmbientParticulateLoad(float dustMgM3, float ashMgM3 = 0.0f, float sporeMgM3 = 0.0f)
    {
        if (float.IsFinite(dustMgM3))
        {
            _ambientDustBaselineMgM3 = Math.Clamp(dustMgM3, 0.0f, 50000.0f);
        }

        if (float.IsFinite(ashMgM3))
        {
            _ambientAshBaselineMgM3 = Math.Clamp(ashMgM3, 0.0f, 50000.0f);
        }

        if (float.IsFinite(sporeMgM3))
        {
            _ambientSporeBaselineMgM3 = Math.Clamp(sporeMgM3, 0.0f, 50000.0f);
        }
    }

    /// <summary>
    /// Manually triggers an electromagnetic/pneumatic rapping discharge cleaning cycle on <paramref name="nodeId"/>.
    /// </summary>
    public bool TriggerRapping(uint nodeId)
    {
        Span<ElectrostaticPrecipitatorNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0 || nodes[idx].IsActive == 0 || nodes[idx].IsArcOverFault)
        {
            return false;
        }

        ref ElectrostaticPrecipitatorNode node = ref nodes[idx];
        if (node.HopperDustMassKg >= node.HopperCapacityKg - 1e-4f)
        {
            node.Status = ElectrostaticPrecipitatorStatus.HopperFull;
            return false;
        }

        if (node.RappingTicksRemaining <= 0)
        {
            node.RappingTicksRemaining = RapDurationTicks;
            node.RapCycleCount++;
            node.Status = ElectrostaticPrecipitatorStatus.Rapping;
        }

        return true;
    }

    /// <summary>
    /// Triggers rapping discharge cleaning on all active non-faulted units. Returns count triggered.
    /// </summary>
    public int TriggerRappingAll()
    {
        Span<ElectrostaticPrecipitatorNode> nodes = _nodes.AsSpan();
        int count = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive != 0 && TriggerRapping(nodes[i].NodeId))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Empties the collected mineral dust/ash/spore hopper on <paramref name="nodeId"/>, returning mass removed in kg.
    /// </summary>
    public float EmptyHopper(uint nodeId)
    {
        Span<ElectrostaticPrecipitatorNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return 0.0f;
        }

        ref ElectrostaticPrecipitatorNode node = ref nodes[idx];
        float removed = node.HopperDustMassKg;
        node.HopperDustMassKg = 0.0f;
        if (node.Status == ElectrostaticPrecipitatorStatus.HopperFull)
        {
            node.Status = node.TargetVoltageKv > 0.0f
                ? ElectrostaticPrecipitatorStatus.Nominal
                : ElectrostaticPrecipitatorStatus.Offline;
        }

        return removed;
    }

    /// <summary>
    /// Empties all unit hoppers and returns total mineral dust mass removed in kg.
    /// </summary>
    public float EmptyAllHoppers()
    {
        Span<ElectrostaticPrecipitatorNode> nodes = _nodes.AsSpan();
        float totalRemoved = 0.0f;
        for (int i = 0; i < nodes.Length; i++)
        {
            totalRemoved += EmptyHopper(nodes[i].NodeId);
        }

        return totalRemoved;
    }

    /// <summary>
    /// Clears a latched high-voltage arc-over fault on <paramref name="nodeId"/> and clamps target voltage
    /// safely below current dielectric breakdown if needed.
    /// </summary>
    public bool ResetArcOverFault(uint nodeId)
    {
        Span<ElectrostaticPrecipitatorNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        ref ElectrostaticPrecipitatorNode node = ref nodes[idx];
        if (node.Status == ElectrostaticPrecipitatorStatus.ArcOverFault)
        {
            float safeLimit = MathF.Max(MinTargetVoltageKv, node.SparkOverVoltageKv * 0.85f);
            node.TargetVoltageKv = MathF.Min(node.TargetVoltageKv, safeLimit);
            node.CoronaVoltageKv = MathF.Min(node.CoronaVoltageKv, 12.0f);
            node.CoronaCurrentMa = 0.0f;
            node.Status = node.TargetVoltageKv > 0.0f
                ? ElectrostaticPrecipitatorStatus.Nominal
                : ElectrostaticPrecipitatorStatus.Offline;
        }

        return true;
    }

    /// <summary>
    /// Resets all latched arc-over faults across active units. Returns count reset.
    /// </summary>
    public int ResetAllFaults()
    {
        Span<ElectrostaticPrecipitatorNode> nodes = _nodes.AsSpan();
        int reset = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsArcOverFault && ResetArcOverFault(nodes[i].NodeId))
            {
                reset++;
            }
        }

        return reset;
    }

    /// <summary>
    /// Looks up a precipitator node by <paramref name="nodeId"/> without heap allocations.
    /// </summary>
    public bool TryGetNode(uint nodeId, out ElectrostaticPrecipitatorNode node)
    {
        ReadOnlySpan<ElectrostaticPrecipitatorNode> nodes = _nodes.AsReadOnlySpan();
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
    /// Copies active precipitator nodes into <paramref name="destination"/> for lock-free snapshot publishing.
    /// </summary>
    public int CopyUnitsTo(Span<ElectrostaticPrecipitatorNode> destination)
    {
        ReadOnlySpan<ElectrostaticPrecipitatorNode> nodes = _nodes.AsReadOnlySpan();
        int count = Math.Min(nodes.Length, destination.Length);
        nodes.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Reads the latest published <see cref="ElectrostaticPrecipitatorSnapshotFrame"/> lock-free via <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public ElectrostaticPrecipitatorSnapshotFrame ReadSnapshot() => _snapshotBuffer.Current.Summary;

    /// <summary>
    /// Attempts to read the latest published <see cref="ElectrostaticPrecipitatorSnapshotFrame"/> lock-free.
    /// </summary>
    public bool TryGetSnapshot(out ElectrostaticPrecipitatorSnapshotFrame frame)
    {
        ElectrostaticPrecipitatorSnapshotBuffer current = _snapshotBuffer.Current;
        frame = current.Summary;
        return current.Initialized;
    }

    /// <summary>
    /// Clears all registered nodes and telemetry without freeing preallocated buffers.
    /// </summary>
    public void Reset()
    {
        _nodes.Clear();
        _nextNodeId = 1u;
        _latestSnapshot = default;
        PublishSnapshotLocked();
    }

    /// <summary>
    /// Advances all electrostatic dust precipitators by one deterministic 60 Hz tick, coupling with
    /// <paramref name="voxelVolume"/> and publishing an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// Zero steady-state heap allocations.
    /// </summary>
    public ElectrostaticPrecipitatorSnapshotFrame Step(ulong microTickIndex, IVoxelVolume? voxelVolume = null)
    {
        Span<ElectrostaticPrecipitatorNode> nodes = _nodes.AsSpan();
        int len = nodes.Length;

        int activeCount = 0;
        int rappingCount = 0;
        int faultedCount = 0;
        int hopperFullCount = 0;
        int coupledVoxels = 0;
        int scrubbedVoxels = 0;

        float voltageSumKv = 0.0f;
        float totalCurrentMa = 0.0f;
        float efficiencySum = 0.0f;
        float inletSum = 0.0f;
        float outletSum = 0.0f;
        float totalCaptureRateMgS = 0.0f;
        float totalHopperKg = 0.0f;
        float saturationSum = 0.0f;
        float totalOzoneMgS = 0.0f;
        float peakOzonePpm = 0.0f;
        float totalPowerKw = 0.0f;
        uint totalRapCycles = 0u;
        uint totalArcOvers = 0u;

        for (int i = 0; i < len; i++)
        {
            ref ElectrostaticPrecipitatorNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }

            activeCount++;

            // 1. Sample surrounding IVoxelVolume particulate sources, temperature & moisture
            SampleVoxelParticulateEnvironment(
                in node,
                voxelVolume,
                out float envTempK,
                out float envMoisture01,
                out float voxelDustMgM3,
                out float voxelAshMgM3,
                out float voxelSporeMgM3,
                out int voxelsSampled);

            coupledVoxels += voxelsSampled;
            node.EnvTempK = envTempK;
            node.EnvMoisture01 = envMoisture01;
            node.AmbientDustMgM3 = _ambientDustBaselineMgM3 + voxelDustMgM3;
            node.AmbientAshMgM3 = _ambientAshBaselineMgM3 + voxelAshMgM3;
            node.AmbientSporeMgM3 = _ambientSporeBaselineMgM3 + voxelSporeMgM3;
            node.InletParticulateMgM3 = node.AmbientDustMgM3 + node.AmbientAshMgM3 + node.AmbientSporeMgM3;

            // 2. Peek's Law corona onset & dielectric spark-over breakdown thresholds
            float airDensityFactor = Math.Clamp(AmbientCavernTempK / MathF.Max(200.0f, envTempK), 0.25f, 1.35f);
            node.CoronaOnsetKv = Math.Clamp(18.0f * airDensityFactor * (1.0f + (0.08f * envMoisture01)), 10.0f, 32.0f);
            node.PlateSaturation01 = node.PlateCapacityKg > 0.0f
                ? Math.Clamp(node.PlateDustLoadKg / node.PlateCapacityKg, 0.0f, 1.0f)
                : 0.0f;
            node.SparkOverVoltageKv = Math.Clamp(
                82.0f * airDensityFactor * (1.0f - (0.38f * envMoisture01)) * (1.0f - (0.20f * node.PlateSaturation01)),
                24.0f,
                92.0f);

            node.EffectivePlateAreaM2 = node.PlateAreaM2 * (1.0f - (0.58f * node.PlateSaturation01));

            // 3. Faulted state handling (HV breaker tripped)
            if (node.IsArcOverFault)
            {
                node.CoronaVoltageKv = MathF.Max(0.0f, node.CoronaVoltageKv - (120.0f * FixedDeltaTime));
                node.CoronaCurrentMa = 0.0f;
                node.MigrationVelocityMps = 0.0f;
                node.CollectionEfficiency01 = 0.0f;
                node.OutletParticulateMgM3 = node.InletParticulateMgM3;
                node.CaptureRateMgPerSec = 0.0f;
                node.OzoneProductionMgPerSec = 0.0f;
                node.LocalOzonePpm = MathF.Max(0.0f, node.LocalOzonePpm * (1.0f - (0.25f * FixedDeltaTime)));
                node.PowerDrawKw = 0.0f;
                node.RappingTicksRemaining = 0;

                faultedCount++;
                inletSum += node.InletParticulateMgM3;
                outletSum += node.OutletParticulateMgM3;
                totalHopperKg += node.HopperDustMassKg;
                saturationSum += node.PlateSaturation01;
                if (node.LocalOzonePpm > peakOzonePpm) peakOzonePpm = node.LocalOzonePpm;
                totalRapCycles += node.RapCycleCount;
                totalArcOvers += node.ArcOverCount;
                continue;
            }

            // 4. Automated rapping / discharge cleaning trigger check
            bool hopperFull = node.HopperDustMassKg >= node.HopperCapacityKg - 1e-4f;
            if (node.AutoRappingEnabled != 0 &&
                !hopperFull &&
                node.RappingTicksRemaining <= 0 &&
                node.PlateSaturation01 >= AutoRapSaturationThreshold01)
            {
                node.RappingTicksRemaining = RapDurationTicks;
                node.RapCycleCount++;
            }

            // 5. Energization, rapping cycle & arc-over check
            if (node.RappingTicksRemaining > 0)
            {
                node.RappingTicksRemaining--;
                node.Status = ElectrostaticPrecipitatorStatus.Rapping;

                // De-energize plates safely during rapping so collected cake shears into hopper
                float safeBleedKv = node.CoronaOnsetKv * 0.25f;
                node.CoronaVoltageKv += (safeBleedKv - node.CoronaVoltageKv) * Math.Clamp(12.0f * FixedDeltaTime, 0.0f, 1.0f);
                node.CoronaCurrentMa = 0.0f;
                node.MigrationVelocityMps = 0.0f;
                node.CollectionEfficiency01 = 0.0f;
                node.OutletParticulateMgM3 = node.InletParticulateMgM3;
                node.CaptureRateMgPerSec = 0.0f;
                node.OzoneProductionMgPerSec = 0.0f;

                // Dislodge plate dust cake into lower mineral hopper
                float hopperRoomKg = MathF.Max(0.0f, node.HopperCapacityKg - node.HopperDustMassKg);
                if (hopperRoomKg > 0.0f && node.PlateDustLoadKg > 0.0f)
                {
                    float dislodgeKg = node.RappingTicksRemaining == 0
                        ? node.PlateDustLoadKg
                        : MathF.Min(node.PlateDustLoadKg, node.PlateCapacityKg * (1.8f * FixedDeltaTime));
                    float transferKg = MathF.Min(dislodgeKg, hopperRoomKg);
                    node.PlateDustLoadKg = MathF.Max(0.0f, node.PlateDustLoadKg - transferKg);
                    node.HopperDustMassKg += transferKg;
                }

                node.PlateSaturation01 = node.PlateCapacityKg > 0.0f
                    ? Math.Clamp(node.PlateDustLoadKg / node.PlateCapacityKg, 0.0f, 1.0f)
                    : 0.0f;

                node.PowerDrawKw = (node.AirflowM3PerSec * FanSpecificPowerKwPerM3S) + RappingSolenoidPowerKw;
                node.LocalOzonePpm = MathF.Max(0.0f, node.LocalOzonePpm - ((0.06f * node.AirflowM3PerSec) * node.LocalOzonePpm * FixedDeltaTime));

                rappingCount++;
            }
            else if (node.TargetVoltageKv <= 0.05f)
            {
                node.Status = hopperFull
                    ? ElectrostaticPrecipitatorStatus.HopperFull
                    : ElectrostaticPrecipitatorStatus.Offline;
                node.CoronaVoltageKv = MathF.Max(0.0f, node.CoronaVoltageKv - (VoltageRampRateKvPerSec * FixedDeltaTime));
                node.CoronaCurrentMa = 0.0f;
                node.MigrationVelocityMps = 0.0f;
                node.CollectionEfficiency01 = 0.0f;
                node.OutletParticulateMgM3 = node.InletParticulateMgM3;
                node.CaptureRateMgPerSec = 0.0f;
                node.OzoneProductionMgPerSec = 0.0f;
                node.LocalOzonePpm = MathF.Max(0.0f, node.LocalOzonePpm - (0.18f * node.LocalOzonePpm * FixedDeltaTime));
                node.PowerDrawKw = 0.0f;
            }
            else
            {
                // Ramp HV corona electrode toward TargetVoltageKv
                float deltaV = node.TargetVoltageKv - node.CoronaVoltageKv;
                float maxStep = VoltageRampRateKvPerSec * FixedDeltaTime;
                node.CoronaVoltageKv += Math.Clamp(deltaV, -maxStep, maxStep);

                // Spark-over breakdown check
                if (node.CoronaVoltageKv >= node.SparkOverVoltageKv)
                {
                    node.Status = ElectrostaticPrecipitatorStatus.ArcOverFault;
                    node.ArcOverCount++;
                    node.CoronaVoltageKv = 0.0f;
                    node.CoronaCurrentMa = 0.0f;
                    node.MigrationVelocityMps = 0.0f;
                    node.CollectionEfficiency01 = 0.0f;
                    node.OutletParticulateMgM3 = node.InletParticulateMgM3;
                    node.CaptureRateMgPerSec = 0.0f;
                    node.OzoneProductionMgPerSec = 0.0f;
                    node.PowerDrawKw = 0.0f;

                    faultedCount++;
                    inletSum += node.InletParticulateMgM3;
                    outletSum += node.OutletParticulateMgM3;
                    totalHopperKg += node.HopperDustMassKg;
                    saturationSum += node.PlateSaturation01;
                    if (node.LocalOzonePpm > peakOzonePpm) peakOzonePpm = node.LocalOzonePpm;
                    totalRapCycles += node.RapCycleCount;
                    totalArcOvers += node.ArcOverCount;
                    continue;
                }

                // Townsend corona current curve: I = k * V * (V - V_onset)
                if (node.CoronaVoltageKv > node.CoronaOnsetKv)
                {
                    float overV = node.CoronaVoltageKv - node.CoronaOnsetKv;
                    float dustResistiveDamping = 1.0f - (0.35f * node.PlateSaturation01);
                    float moistureConductance = 1.0f + (0.28f * node.EnvMoisture01);
                    node.CoronaCurrentMa = Math.Clamp(
                        0.065f * node.CoronaVoltageKv * overV * dustResistiveDamping * moistureConductance,
                        0.0f,
                        180.0f);
                }
                else
                {
                    node.CoronaCurrentMa = 0.0f;
                }

                // Effective drift velocity w and Deutsch-Anderson collection efficiency
                if (node.CoronaCurrentMa > 0.01f)
                {
                    float fieldRatio = Math.Clamp((node.CoronaVoltageKv - node.CoronaOnsetKv) / 40.0f, 0.0f, 1.8f);
                    float chargeFactor = Math.Clamp(node.CoronaCurrentMa / 35.0f, 0.0f, 1.6f);
                    node.MigrationVelocityMps = Math.Clamp(
                        0.18f * (0.45f + (0.55f * fieldRatio)) * MathF.Sqrt(chargeFactor),
                        0.0f,
                        0.55f);
                }
                else
                {
                    node.MigrationVelocityMps = 0.0f;
                }

                node.CollectionEfficiency01 = ComputeDeutschAndersonEfficiency(
                    node.MigrationVelocityMps,
                    node.EffectivePlateAreaM2,
                    node.AirflowM3PerSec);

                node.OutletParticulateMgM3 = node.InletParticulateMgM3 * (1.0f - node.CollectionEfficiency01);
                node.CaptureRateMgPerSec = (node.InletParticulateMgM3 - node.OutletParticulateMgM3) * node.AirflowM3PerSec;

                // Accumulate captured particulate cake onto collector plates (1 mg = 1e-6 kg)
                float capturedKg = node.CaptureRateMgPerSec * 1e-6f * FixedDeltaTime;
                node.PlateDustLoadKg = Math.Clamp(node.PlateDustLoadKg + capturedKg, 0.0f, node.PlateCapacityKg);
                node.PlateSaturation01 = node.PlateCapacityKg > 0.0f
                    ? Math.Clamp(node.PlateDustLoadKg / node.PlateCapacityKg, 0.0f, 1.0f)
                    : 0.0f;

                // Corona ozone byproduct generation & airflow dilution
                node.OzoneProductionMgPerSec = node.CoronaVoltageKv * node.CoronaCurrentMa * 0.0042f;
                float targetOzonePpm = node.OzoneProductionMgPerSec / MathF.Max(0.5f, node.AirflowM3PerSec * 1.4f);
                node.LocalOzonePpm = Math.Clamp(
                    node.LocalOzonePpm + ((targetOzonePpm - node.LocalOzonePpm) * Math.Clamp(1.6f * FixedDeltaTime, 0.0f, 1.0f)),
                    0.0f,
                    25.0f);

                // Power draw: HV transformer-rectifier + induced-draft blower fan
                float hvPowerKw = (node.CoronaVoltageKv * node.CoronaCurrentMa * 0.001f) / TransformerEfficiency;
                float fanPowerKw = node.AirflowM3PerSec * FanSpecificPowerKwPerM3S;
                node.PowerDrawKw = hvPowerKw + fanPowerKw;

                // Couple captured scrubbing back into IVoxelVolume air & particulate surface strata
                if (voxelVolume != null && node.CaptureRateMgPerSec > 5.0f && (microTickIndex % 10UL) == 0UL)
                {
                    scrubbedVoxels += ScrubVoxelNeighborhood(in node, voxelVolume);
                }

                // Update nominal / saturated / hopper-full status
                hopperFull = node.HopperDustMassKg >= node.HopperCapacityKg - 1e-4f;
                if (hopperFull)
                {
                    node.Status = ElectrostaticPrecipitatorStatus.HopperFull;
                }
                else if (node.PlateSaturation01 >= AutoRapSaturationThreshold01)
                {
                    node.Status = ElectrostaticPrecipitatorStatus.PlateSaturated;
                }
                else
                {
                    node.Status = ElectrostaticPrecipitatorStatus.Nominal;
                }
            }

            if (node.Status == ElectrostaticPrecipitatorStatus.HopperFull)
            {
                hopperFullCount++;
            }

            voltageSumKv += node.CoronaVoltageKv;
            totalCurrentMa += node.CoronaCurrentMa;
            efficiencySum += node.CollectionEfficiency01;
            inletSum += node.InletParticulateMgM3;
            outletSum += node.OutletParticulateMgM3;
            totalCaptureRateMgS += node.CaptureRateMgPerSec;
            totalHopperKg += node.HopperDustMassKg;
            saturationSum += node.PlateSaturation01;
            totalOzoneMgS += node.OzoneProductionMgPerSec;
            if (node.LocalOzonePpm > peakOzonePpm) peakOzonePpm = node.LocalOzonePpm;
            totalPowerKw += node.PowerDrawKw;
            totalRapCycles += node.RapCycleCount;
            totalArcOvers += node.ArcOverCount;
        }

        _latestSnapshot = new ElectrostaticPrecipitatorSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            RappingNodeCount = rappingCount,
            FaultedNodeCount = faultedCount,
            HopperFullCount = hopperFullCount,
            MeanCoronaVoltageKv = activeCount > 0 ? voltageSumKv / activeCount : 0.0f,
            TotalCoronaCurrentMa = totalCurrentMa,
            MeanCollectionEfficiency01 = activeCount > 0 ? efficiencySum / activeCount : 0.0f,
            MeanInletParticulateMgM3 = activeCount > 0 ? inletSum / activeCount : 0.0f,
            MeanOutletParticulateMgM3 = activeCount > 0 ? outletSum / activeCount : 0.0f,
            TotalCaptureRateMgPerSec = totalCaptureRateMgS,
            TotalHopperDustMassKg = totalHopperKg,
            MeanPlateSaturation01 = activeCount > 0 ? saturationSum / activeCount : 0.0f,
            TotalOzoneProductionMgPerSec = totalOzoneMgS,
            PeakOzonePpm = peakOzonePpm,
            TotalPowerDrawKw = totalPowerKw,
            TotalRapCycles = totalRapCycles,
            TotalArcOverEvents = totalArcOvers,
            CoupledVoxelsStepped = coupledVoxels,
            ScrubbedVoxelsCount = scrubbedVoxels
        };

        PublishSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        ElectrostaticPrecipitatorSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyUnitsTo(next.Nodes);
        next.GlobalTargetVoltageKv = _globalTargetVoltageKv;
        next.AmbientDustOverrideMgM3 = _ambientDustBaselineMgM3;
        next.AmbientAshOverrideMgM3 = _ambientAshBaselineMgM3;
        next.AmbientSporeOverrideMgM3 = _ambientSporeBaselineMgM3;
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindIndexById(ReadOnlySpan<ElectrostaticPrecipitatorNode> nodes, uint nodeId)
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
    private static void SampleVoxelParticulateEnvironment(
        in ElectrostaticPrecipitatorNode node,
        IVoxelVolume? voxelVolume,
        out float envTempK,
        out float envMoisture01,
        out float voxelDustMgM3,
        out float voxelAshMgM3,
        out float voxelSporeMgM3,
        out int voxelsSampled)
    {
        if (voxelVolume == null)
        {
            envTempK = AmbientCavernTempK;
            envMoisture01 = 0.30f;
            voxelDustMgM3 = 0.0f;
            voxelAshMgM3 = 0.0f;
            voxelSporeMgM3 = 0.0f;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int count = 0;
        float tempSumK = 0.0f;
        float moistureSum = 0.0f;
        float dustSum = 0.0f;
        float ashSum = 0.0f;
        float sporeSum = 0.0f;

        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    Voxel v = voxelVolume.GetVoxel(cx + dx, cy + dy, cz + dz);
                    count++;

                    float vTempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                    tempSumK += vTempK;

                    float vMoist = v.Sliders.MoistureSlider;
                    if (v.Material == MaterialId.LiquidWater)
                    {
                        vMoist = 1.0f;
                    }
                    moistureSum += vMoist;

                    // Classify voxel particulate contributions (dust, volcanic/coal ash, fungal spores)
                    float strainDust = v.Sliders.StrainNormalized * 14.0f;
                    switch (v.Material)
                    {
                        case MaterialId.SoilSilt:
                        case MaterialId.SoilSand:
                        case MaterialId.SoilClay:
                        case MaterialId.SoilLoam:
                            dustSum += 16.0f * (1.0f - 0.45f * vMoist) + strainDust;
                            break;

                        case MaterialId.RockBituminousCoal:
                        case MaterialId.RockLignite:
                        case MaterialId.MineralSlag:
                            ashSum += 22.0f + strainDust;
                            break;

                        case MaterialId.LiquidMagma:
                            ashSum += 48.0f;
                            break;

                        case MaterialId.FloraSporeCap:
                        case MaterialId.FloraBioluminescentFungus:
                        case MaterialId.FloraPlumpHelmet:
                        case MaterialId.WoodTowerCap:
                            sporeSum += 28.0f;
                            break;

                        case MaterialId.SoilHumus:
                        case MaterialId.SoilPeat:
                            sporeSum += 10.0f;
                            dustSum += 6.0f;
                            break;

                        default:
                            if (v.IsSolid)
                            {
                                dustSum += strainDust;
                                if (vTempK > 340.0f)
                                {
                                    ashSum += (vTempK - 340.0f) * 0.08f;
                                }
                            }
                            else if (vTempK > 315.0f)
                            {
                                // Thermal plume suspension in air cells
                                ashSum += (vTempK - 315.0f) * 0.05f;
                            }
                            break;
                    }
                }
            }
        }

        voxelsSampled = count;
        envTempK = count > 0 ? tempSumK / count : AmbientCavernTempK;
        envMoisture01 = count > 0 ? Math.Clamp(moistureSum / count, 0.08f, 1.0f) : 0.30f;

        float invCount = count > 0 ? 1.0f / count : 0.0f;
        voxelDustMgM3 = dustSum * invCount * 2.5f;
        voxelAshMgM3 = ashSum * invCount * 2.5f;
        voxelSporeMgM3 = sporeSum * invCount * 2.5f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ScrubVoxelNeighborhood(
        in ElectrostaticPrecipitatorNode node,
        IVoxelVolume voxelVolume)
    {
        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int scrubbed = 0;
        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    if (scrubbed >= MaxScrubbedVoxelsPerNodePerTick)
                    {
                        return scrubbed;
                    }

                    int vx = cx + dx;
                    int vy = cy + dy;
                    int vz = cz + dz;
                    Voxel v = voxelVolume.GetVoxel(vx, vy, vz);

                    // Scrub residual dust strain from exposed non-architectural strata or cool smoky air cells
                    if (!v.IsArchitectural && v.Sliders.StrainQuantum > 0)
                    {
                        byte nextStrain = (byte)(v.Sliders.StrainQuantum - 1);
                        Voxel updated = new(
                            v.Material,
                            v.TemperatureK,
                            v.Bioluminescence,
                            v.Flags,
                            v.LightLevel,
                            v.FluidVolume,
                            v.Sliders.WithStrainQuantum(nextStrain));
                        if (voxelVolume.SetVoxel(vx, vy, vz, updated))
                        {
                            scrubbed++;
                        }
                    }
                    else if (v.IsAir && v.TemperatureK > Voxel.StandardRoomTemperatureK + 2)
                    {
                        ushort cooledK = (ushort)Math.Max((int)Voxel.StandardRoomTemperatureK, v.TemperatureK - 2);
                        Voxel updated = new(
                            v.Material,
                            cooledK,
                            v.Bioluminescence,
                            v.Flags,
                            v.LightLevel,
                            v.FluidVolume,
                            v.Sliders);
                        if (voxelVolume.SetVoxel(vx, vy, vz, updated))
                        {
                            scrubbed++;
                        }
                    }
                }
            }
        }

        return scrubbed;
    }
}
