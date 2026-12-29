using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and superconducting phase state of a <see cref="SuperconductingLevitationNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum SuperconductingLevitationStatus : byte
{
    Offline = 0,
    MeissnerLocked = 1,
    PinnedBearing = 2,
    CriticalDrift = 3,
    Quenched = 4
}

/// <summary>
/// Unmanaged Type-II YBCO superconducting flux-pinning levitation pad state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="SuperconductingFluxLevitationEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SuperconductingLevitationNode
{
    public uint NodeId;
    public Vector3 Position;
    public float CriticalTempTcK;
    public float CriticalFieldHc0Tesla;
    public float CriticalFieldHcT;
    public float AppliedFieldTesla;
    public float StatorTempK;
    public float TargetGapMeters;
    public float LevitationGapMeters;
    public float VerticalVelocityMps;
    public float RotorSpinRadPerSec;
    public float LoadMassKg;
    public float PinningStiffnessNPerM;
    public float MagneticDragN;
    public float LevitationForceN;
    public float QuenchHeatSpikeKj;
    public float CoolingPowerKw;
    public float AmbientTempK;
    public SuperconductingLevitationStatus Status;
    public byte IsEnergized;
    public byte IsActive;
    private byte _reserved;

    /// <summary>Stator superconductor temperature converted to Celsius.</summary>
    public readonly float StatorTempC => SimulationConstants.KelvinToCelsius(StatorTempK);

    /// <summary>Critical temperature converted to Celsius.</summary>
    public readonly float CriticalTempTcC => SimulationConstants.KelvinToCelsius(CriticalTempTcK);

    /// <summary>Normalized Meissner thermal margin in [0, 1] before reaching T_c.</summary>
    public readonly float MeissnerMargin01 => CriticalTempTcK > 0.001f
        ? Math.Clamp((CriticalTempTcK - StatorTempK) / CriticalTempTcK, 0.0f, 1.0f)
        : 0.0f;

    /// <summary>True when the pad remains below its critical temperature and critical field curve.</summary>
    public readonly bool IsSuperconducting =>
        Status == SuperconductingLevitationStatus.MeissnerLocked ||
        Status == SuperconductingLevitationStatus.PinnedBearing ||
        Status == SuperconductingLevitationStatus.CriticalDrift;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="SuperconductingFluxLevitationEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SuperconductingLevitationSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int MeissnerLockedCount;
    public int PinnedBearingCount;
    public int CriticalDriftCount;
    public int QuenchedCount;
    public int OfflineCount;
    public float MeanStatorTempK;
    public float MinStatorTempK;
    public float MaxStatorTempK;
    public float MeanLevitationGapM;
    public float TotalLoadMassKg;
    public float TotalLevitationForceN;
    public float TotalMagneticDragN;
    public float MeanCriticalFieldHcT;
    public float TotalQuenchHeatSpikeKj;
    public float TotalCoolingPowerKw;
    public int CoupledVoxelsStepped;
    public int CryoPipeNodesCoupled;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class SuperconductingLevitationSnapshotBuffer
{
    public SuperconductingLevitationSnapshotFrame Summary;
    public readonly SuperconductingLevitationNode[] Nodes =
        new SuperconductingLevitationNode[SuperconductingFluxLevitationEngine.MaxNodes];
    public int NodeCount;
    public float GlobalFieldScale;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic superconducting flux-pinning levitation engine.
/// Models Type-II YBCO Meissner critical-temperature and parabolic critical-field curves
/// (<c>H_c(T) = H_c0 * (1 - (T / T_c)^2)</c>), flux-pinning spring-damper levitation gap &amp;
/// cryo-bearing load sag, rotational/vertical eddy &amp; flux-creep magnetic drag, and
/// quench thermal runaway heat spikes with bidirectional coupling to <see cref="IVoxelVolume"/>,
/// <see cref="UnifiedPotentialField"/>, optional <see cref="CryogenicBrinePipeEngine"/>, and
/// <see cref="CausalFluxBus"/>.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class SuperconductingFluxLevitationEngine
{
    public const int MaxNodes = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const float DefaultCriticalTempTcK = 93.0f; // YBCO ~93 K (-180.15 C)
    public const float MinCriticalTempTcK = 35.0f;
    public const float MaxCriticalTempTcK = 140.0f;
    public const float DefaultCriticalFieldHc0Tesla = 14.0f;
    public const float DefaultAppliedFieldTesla = 3.8f;
    public const float MaxAppliedFieldTesla = 24.0f;
    public const float DefaultStatorTempK = 74.0f; // Sub-cooled LN2 bath (~74 K)
    public const float MinStatorTempK = 4.2f;
    public const float MaxStatorTempK = 1400.0f;
    public const float DefaultTargetGapMeters = 0.45f;
    public const float MinTargetGapMeters = 0.08f;
    public const float MaxTargetGapMeters = 1.80f;
    public const float DefaultLoadMassKg = 45.0f;
    public const float MinLoadMassKg = 1.0f;
    public const float MaxLoadMassKg = 5000.0f;
    public const float BaselineRotorMassKg = 12.0f;

    private const float GravityMps2 = 9.81f;
    private const float AmbientCavernTempK = 293.15f;
    private const float NominalPinningStiffnessNPerM = 9600.0f;
    private const float StatorThermalCapacityKjPerK = 6.5f;
    private const float CryoBaseCoolingKw = 5.4f;
    private const float CryoPipeCouplingRangeMeters = 18.0f;
    private const float QuenchRecoveryTempRatio = 0.88f;
    private const int SampleRadiusVoxels = 1;
    private const byte SourcePillarId = 14;

    private readonly ContiguousBuffer<SuperconductingLevitationNode> _nodes;
    private readonly float[] _storedMagneticEnergyKj;
    private readonly float[] _pendingQuenchSpikeKj;
    private readonly SuperconductingLevitationSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<SuperconductingLevitationSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private float _globalFieldScale;
    private uint _nextNodeId;
    private SuperconductingLevitationSnapshotFrame _latestSnapshot;
    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public SuperconductingFluxLevitationEngine()
    {
        _nodes = new ContiguousBuffer<SuperconductingLevitationNode>(MaxNodes);
        _storedMagneticEnergyKj = new float[MaxNodes];
        _pendingQuenchSpikeKj = new float[MaxNodes];

        _globalFieldScale = 1.0f;
        _nextNodeId = 1u;

        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].GlobalFieldScale = _globalFieldScale;
        _snapshotBuffer = new DoubleBufferedSnapshot<SuperconductingLevitationSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodes.Count;
    public float GlobalFieldScale => _globalFieldScale;
    public SuperconductingLevitationSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<SuperconductingLevitationSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<SuperconductingLevitationNode> Nodes => _nodes.AsReadOnlySpan();
    public UnifiedPotentialField? UnifiedField => _unifiedField;

    /// <summary>
    /// Computes the parabolic Meissner / Type-II critical magnetic field <c>H_c(T)</c> in Tesla:
    /// <c>H_c(T) = H_c0 * (1 - (T / T_c)^2)</c> for <c>T &lt; T_c</c>, and <c>0</c> for <c>T &gt;= T_c</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCriticalFieldTesla(float tempK, float criticalTempTcK, float criticalFieldHc0Tesla)
    {
        if (!float.IsFinite(tempK) || !float.IsFinite(criticalTempTcK) || !float.IsFinite(criticalFieldHc0Tesla))
        {
            return 0.0f;
        }

        if (criticalTempTcK <= 0.001f || criticalFieldHc0Tesla <= 0.0f || tempK >= criticalTempTcK)
        {
            return 0.0f;
        }

        float ratio = MathF.Max(0.0f, tempK / criticalTempTcK);
        float hc = criticalFieldHc0Tesla * (1.0f - (ratio * ratio));
        return hc > 0.0f && float.IsFinite(hc) ? hc : 0.0f;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for thermal/seismic sampling and quench emission.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> so thermal enthalpy coupling
    /// routes through Cluster 1 instead of uncoupled <see cref="IVoxelVolume.SetVoxel"/> bypasses.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField)
    {
        _unifiedField = unifiedField;
    }

    /// <summary>
    /// Registers a superconducting flux-pinning levitation pad at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxNodes"/> is reached.
    /// </summary>
    public uint RegisterPad(
        Vector3 position,
        float loadMassKg = DefaultLoadMassKg,
        float targetGapMeters = DefaultTargetGapMeters,
        float appliedFieldTesla = DefaultAppliedFieldTesla,
        float initialStatorTempK = DefaultStatorTempK,
        float criticalTempTcK = DefaultCriticalTempTcK,
        float criticalFieldHc0Tesla = DefaultCriticalFieldHc0Tesla,
        float rotorSpinRadPerSec = 0.0f,
        bool isEnergized = true)
    {
        if (_nodes.Count >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        float safeTc = float.IsFinite(criticalTempTcK)
            ? Math.Clamp(criticalTempTcK, MinCriticalTempTcK, MaxCriticalTempTcK)
            : DefaultCriticalTempTcK;

        float safeHc0 = float.IsFinite(criticalFieldHc0Tesla)
            ? Math.Clamp(criticalFieldHc0Tesla, 1.0f, 35.0f)
            : DefaultCriticalFieldHc0Tesla;

        float safeField = float.IsFinite(appliedFieldTesla)
            ? Math.Clamp(appliedFieldTesla, 0.0f, MaxAppliedFieldTesla)
            : DefaultAppliedFieldTesla;

        float safeTempK = float.IsFinite(initialStatorTempK)
            ? Math.Clamp(initialStatorTempK, MinStatorTempK, MaxStatorTempK)
            : DefaultStatorTempK;

        float safeGap = float.IsFinite(targetGapMeters)
            ? Math.Clamp(targetGapMeters, MinTargetGapMeters, MaxTargetGapMeters)
            : DefaultTargetGapMeters;

        float safeMass = float.IsFinite(loadMassKg)
            ? Math.Clamp(loadMassKg, MinLoadMassKg, MaxLoadMassKg)
            : DefaultLoadMassKg;

        float safeSpin = float.IsFinite(rotorSpinRadPerSec)
            ? Math.Clamp(rotorSpinRadPerSec, -250.0f, 250.0f)
            : 0.0f;

        float hcT = ComputeCriticalFieldTesla(safeTempK, safeTc, safeHc0);
        bool quenched = !isEnergized || safeTempK >= safeTc || (safeField * _globalFieldScale) > hcT;

        SuperconductingLevitationStatus initialStatus;
        if (!isEnergized)
        {
            initialStatus = SuperconductingLevitationStatus.Offline;
        }
        else if (safeTempK >= safeTc || (safeField * _globalFieldScale) > hcT)
        {
            initialStatus = SuperconductingLevitationStatus.Quenched;
        }
        else if (safeTempK >= safeTc * 0.85f || (safeField * _globalFieldScale) > hcT * 0.85f)
        {
            initialStatus = SuperconductingLevitationStatus.CriticalDrift;
        }
        else if (safeMass > 15.0f || MathF.Abs(safeSpin) > 0.25f)
        {
            initialStatus = SuperconductingLevitationStatus.PinnedBearing;
        }
        else
        {
            initialStatus = SuperconductingLevitationStatus.MeissnerLocked;
        }

        uint id = _nextNodeId++;
        int slot = _nodes.Count;
        _storedMagneticEnergyKj[slot] = isEnergized && !quenched ? (1.8f * safeField * safeField) : 0.0f;
        _pendingQuenchSpikeKj[slot] = 0.0f;

        _nodes.Add(new SuperconductingLevitationNode
        {
            NodeId = id,
            Position = safePos,
            CriticalTempTcK = safeTc,
            CriticalFieldHc0Tesla = safeHc0,
            CriticalFieldHcT = hcT,
            AppliedFieldTesla = safeField,
            StatorTempK = safeTempK,
            TargetGapMeters = safeGap,
            LevitationGapMeters = quenched ? 0.0f : safeGap,
            VerticalVelocityMps = 0.0f,
            RotorSpinRadPerSec = safeSpin,
            LoadMassKg = safeMass,
            PinningStiffnessNPerM = quenched ? 0.0f : NominalPinningStiffnessNPerM,
            MagneticDragN = 0.0f,
            LevitationForceN = quenched ? 0.0f : safeMass * GravityMps2,
            QuenchHeatSpikeKj = 0.0f,
            CoolingPowerKw = CryoBaseCoolingKw,
            AmbientTempK = AmbientCavernTempK,
            Status = initialStatus,
            IsEnergized = isEnergized ? (byte)1 : (byte)0,
            IsActive = 1
        });

        return id;
    }

    /// <summary>Updates the suspended load mass in kg on pad <paramref name="nodeId"/>.</summary>
    public bool SetLoadMass(uint nodeId, float loadMassKg)
    {
        if (!float.IsFinite(loadMassKg))
        {
            return false;
        }

        Span<SuperconductingLevitationNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].LoadMassKg = Math.Clamp(loadMassKg, MinLoadMassKg, MaxLoadMassKg);
        return true;
    }

    /// <summary>Updates the equilibrium flux-pinning levitation gap height in meters on pad <paramref name="nodeId"/>.</summary>
    public bool SetTargetGap(uint nodeId, float targetGapMeters)
    {
        if (!float.IsFinite(targetGapMeters))
        {
            return false;
        }

        Span<SuperconductingLevitationNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].TargetGapMeters = Math.Clamp(targetGapMeters, MinTargetGapMeters, MaxTargetGapMeters);
        return true;
    }

    /// <summary>Updates the applied magnetic field in Tesla on pad <paramref name="nodeId"/>.</summary>
    public bool SetAppliedField(uint nodeId, float appliedFieldTesla)
    {
        if (!float.IsFinite(appliedFieldTesla))
        {
            return false;
        }

        Span<SuperconductingLevitationNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].AppliedFieldTesla = Math.Clamp(appliedFieldTesla, 0.0f, MaxAppliedFieldTesla);
        return true;
    }

    /// <summary>Sets the spinning rotor / flywheel angular speed in rad/s on pad <paramref name="nodeId"/>.</summary>
    public bool SetRotorSpin(uint nodeId, float spinRadPerSec)
    {
        if (!float.IsFinite(spinRadPerSec))
        {
            return false;
        }

        Span<SuperconductingLevitationNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].RotorSpinRadPerSec = Math.Clamp(spinRadPerSec, -250.0f, 250.0f);
        return true;
    }

    /// <summary>Energizes or de-energizes pad <paramref name="nodeId"/>.</summary>
    public bool SetEnergized(uint nodeId, bool energized)
    {
        Span<SuperconductingLevitationNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].IsEnergized = energized ? (byte)1 : (byte)0;
        if (!energized)
        {
            nodes[idx].Status = SuperconductingLevitationStatus.Offline;
        }

        return true;
    }

    /// <summary>Sets the global magnetic field multiplier applied to all active levitation pads.</summary>
    public void SetGlobalFieldScale(float scale)
    {
        if (!float.IsFinite(scale))
        {
            return;
        }

        _globalFieldScale = Math.Clamp(scale, 0.0f, 3.0f);
    }

    /// <summary>
    /// Induces a Meissner quench thermal runaway spike on pad <paramref name="nodeId"/>.
    /// </summary>
    public bool TriggerQuench(uint nodeId, float externalHeatSpikeKj = 180.0f)
    {
        Span<SuperconductingLevitationNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        float safeSpikeKj = float.IsFinite(externalHeatSpikeKj)
            ? Math.Clamp(externalHeatSpikeKj, 25.0f, 1500.0f)
            : 180.0f;

        ref SuperconductingLevitationNode node = ref nodes[idx];
        node.StatorTempK = MathF.Max(node.StatorTempK, node.CriticalTempTcK + 22.0f);
        node.CriticalFieldHcT = 0.0f;
        node.Status = SuperconductingLevitationStatus.Quenched;
        _pendingQuenchSpikeKj[idx] += safeSpikeKj + _storedMagneticEnergyKj[idx];
        _storedMagneticEnergyKj[idx] = 0.0f;
        return true;
    }

    /// <summary>Induces a Meissner quench across all active pads. Returns count quenched.</summary>
    public int TriggerQuenchAll(float externalHeatSpikeKj = 180.0f)
    {
        Span<SuperconductingLevitationNode> nodes = _nodes.AsSpan();
        int quenched = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            if (TriggerQuench(nodes[i].NodeId, externalHeatSpikeKj))
            {
                quenched++;
            }
        }

        return quenched;
    }

    /// <summary>
    /// Cryo-recharges and restores a quenched or offline pad back to nominal sub-critical temperature.
    /// </summary>
    public bool RecoverNode(uint nodeId)
    {
        Span<SuperconductingLevitationNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        ref SuperconductingLevitationNode node = ref nodes[idx];
        node.IsEnergized = 1;
        node.StatorTempK = Math.Clamp(node.CriticalTempTcK * 0.78f, MinStatorTempK, DefaultStatorTempK);
        node.CriticalFieldHcT = ComputeCriticalFieldTesla(node.StatorTempK, node.CriticalTempTcK, node.CriticalFieldHc0Tesla);
        node.QuenchHeatSpikeKj = 0.0f;
        node.VerticalVelocityMps = 0.0f;
        node.LevitationGapMeters = node.TargetGapMeters * 0.85f;
        node.Status = (node.LoadMassKg > 15.0f || MathF.Abs(node.RotorSpinRadPerSec) > 0.25f)
            ? SuperconductingLevitationStatus.PinnedBearing
            : SuperconductingLevitationStatus.MeissnerLocked;
        _storedMagneticEnergyKj[idx] = 1.8f * node.AppliedFieldTesla * node.AppliedFieldTesla;
        _pendingQuenchSpikeKj[idx] = 0.0f;
        return true;
    }

    /// <summary>Cryo-recharges all quenched or faulted pads. Returns count recovered.</summary>
    public int RecoverAllQuenched()
    {
        Span<SuperconductingLevitationNode> nodes = _nodes.AsSpan();
        int count = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            if (nodes[i].Status == SuperconductingLevitationStatus.Quenched ||
                nodes[i].Status == SuperconductingLevitationStatus.CriticalDrift ||
                nodes[i].IsEnergized == 0)
            {
                RecoverNode(nodes[i].NodeId);
                count++;
            }
        }

        return count;
    }

    /// <summary>Looks up a levitation pad by <paramref name="nodeId"/> without heap allocations.</summary>
    public bool TryGetNode(uint nodeId, out SuperconductingLevitationNode node)
    {
        ReadOnlySpan<SuperconductingLevitationNode> nodes = _nodes.AsReadOnlySpan();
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

    /// <summary>Copies active levitation nodes into <paramref name="destination"/> for lock-free snapshots.</summary>
    public int CopyNodesTo(Span<SuperconductingLevitationNode> destination)
    {
        ReadOnlySpan<SuperconductingLevitationNode> nodes = _nodes.AsReadOnlySpan();
        int count = Math.Min(nodes.Length, destination.Length);
        nodes.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>Reads the latest published <see cref="SuperconductingLevitationSnapshotFrame"/> lock-free.</summary>
    public SuperconductingLevitationSnapshotFrame ReadSnapshot() => _snapshotBuffer.Current.Summary;

    /// <summary>Attempts to read the latest published <see cref="SuperconductingLevitationSnapshotFrame"/> lock-free.</summary>
    public bool TryGetSnapshot(out SuperconductingLevitationSnapshotFrame frame)
    {
        SuperconductingLevitationSnapshotBuffer current = _snapshotBuffer.Current;
        frame = current.Summary;
        return current.Initialized;
    }

    /// <summary>Clears all registered nodes and telemetry without freeing preallocated buffers.</summary>
    public void Reset()
    {
        _nodes.Clear();
        Array.Clear(_storedMagneticEnergyKj, 0, _storedMagneticEnergyKj.Length);
        Array.Clear(_pendingQuenchSpikeKj, 0, _pendingQuenchSpikeKj.Length);

        _globalFieldScale = 1.0f;
        _nextNodeId = 1u;
        _latestSnapshot = default;
        PublishSnapshotLocked();
    }

    /// <summary>
    /// Advances the superconducting flux-pinning levitation network by one deterministic 60 Hz tick,
    /// coupling with <paramref name="voxelVolume"/>, <paramref name="unifiedField"/>, optional
    /// <paramref name="cryoPipeEngine"/>, and <paramref name="fluxBus"/>, and publishing an atomic
    /// <see cref="DoubleBufferedSnapshot{T}"/>. Zero steady-state heap allocations.
    /// </summary>
    public SuperconductingLevitationSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        CryogenicBrinePipeEngine? cryoPipeEngine = null,
        CausalFluxBus? fluxBus = null,
        UnifiedPotentialField? unifiedField = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;

        Span<SuperconductingLevitationNode> nodes = _nodes.AsSpan();
        int len = nodes.Length;

        int activeCount = 0;
        int meissnerCount = 0;
        int pinnedCount = 0;
        int driftCount = 0;
        int quenchedCount = 0;
        int offlineCount = 0;
        int coupledVoxelsTotal = 0;
        int cryoNodesCoupledTotal = 0;

        float tempSumK = 0.0f;
        float minTempK = float.MaxValue;
        float maxTempK = float.MinValue;
        float gapSumM = 0.0f;
        float totalLoadKg = 0.0f;
        float totalLevForceN = 0.0f;
        float totalMagDragN = 0.0f;
        float hcSumT = 0.0f;
        float totalQuenchSpikeKj = 0.0f;
        float totalCoolingKw = 0.0f;

        ReadOnlySpan<CryogenicBrinePipeNode> cryoNodes = cryoPipeEngine != null
            ? cryoPipeEngine.Nodes
            : ReadOnlySpan<CryogenicBrinePipeNode>.Empty;

        for (int i = 0; i < len; i++)
        {
            ref SuperconductingLevitationNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }

            activeCount++;

            // 1. Sample UnifiedPotentialField / IVoxelVolume environment
            SampleVoxelAndUnifiedEnvironment(
                in node,
                voxelVolume,
                unifiedField,
                out float envTempK,
                out float envConductanceKwPerK,
                out float magneticOreBoost,
                out int voxelsSampled);

            node.AmbientTempK = envTempK;
            coupledVoxelsTotal += voxelsSampled;

            // 2. Sample CryogenicBrinePipeEngine intermediate cold sink (zero-alloc scan)
            SampleCryoBrinePipeSink(
                in node,
                cryoNodes,
                out float cryoSinkCoolingKw,
                out int cryoCoupledForPad);
            cryoNodesCoupledTotal += cryoCoupledForPad;

            // 3. Sample CausalFluxBus (Thermal & SeismicStrain)
            float externalThermalFlux = 0.0f;
            float seismicStrainFlux = 0.0f;
            if (fluxBus != null)
            {
                externalThermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                seismicStrainFlux = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, microTickIndex);
            }

            float causalHeatKw = float.IsFinite(externalThermalFlux) && externalThermalFlux > 0.0f
                ? Math.Clamp(externalThermalFlux * 0.65f, 0.0f, 35.0f)
                : 0.0f;

            // Seismic excitation perturbs vertical rotor velocity and increases flux-creep heating
            if (float.IsFinite(seismicStrainFlux) && seismicStrainFlux > 0.02f && node.IsEnergized != 0)
            {
                float impulseVel = Math.Clamp(seismicStrainFlux * 0.18f, 0.0f, 1.8f);
                node.VerticalVelocityMps = Math.Clamp(node.VerticalVelocityMps - (impulseVel * FixedDeltaTime * 8.0f), -18.0f, 18.0f);
                causalHeatKw += Math.Clamp(seismicStrainFlux * 1.4f, 0.0f, 12.0f);
            }

            // 4. Evaluate Meissner critical field H_c(T) and thermal balance
            bool wasQuenched = node.Status == SuperconductingLevitationStatus.Quenched;
            float effectiveFieldT = node.IsEnergized != 0
                ? Math.Clamp(node.AppliedFieldTesla * _globalFieldScale, 0.0f, MaxAppliedFieldTesla)
                : 0.0f;

            node.CriticalFieldHcT = ComputeCriticalFieldTesla(
                node.StatorTempK,
                node.CriticalTempTcK,
                node.CriticalFieldHc0Tesla);

            bool exceedsTc = node.StatorTempK >= node.CriticalTempTcK;
            bool exceedsHc = node.IsEnergized != 0 && effectiveFieldT > node.CriticalFieldHcT;
            bool forceQuench = _pendingQuenchSpikeKj[i] > 0.001f;

            if (node.IsEnergized == 0)
            {
                node.Status = SuperconductingLevitationStatus.Offline;
            }
            else if (exceedsTc || exceedsHc || forceQuench)
            {
                if (!wasQuenched)
                {
                    // Newly quenched: dump stored magnetic coil energy into thermal runaway spike
                    float coilDumpKj = _storedMagneticEnergyKj[i] + (0.65f * effectiveFieldT * effectiveFieldT);
                    _storedMagneticEnergyKj[i] = 0.0f;
                    _pendingQuenchSpikeKj[i] += coilDumpKj;
                }

                node.Status = SuperconductingLevitationStatus.Quenched;
            }
            else if (wasQuenched)
            {
                // Hysteresis: remain Quenched until cooled safely below recovery threshold & magnetic energy dissipated
                if (node.StatorTempK <= node.CriticalTempTcK * QuenchRecoveryTempRatio &&
                    effectiveFieldT <= node.CriticalFieldHcT * 0.85f &&
                    _pendingQuenchSpikeKj[i] <= 0.5f)
                {
                    node.Status = (node.LoadMassKg > 15.0f || MathF.Abs(node.RotorSpinRadPerSec) > 0.25f)
                        ? SuperconductingLevitationStatus.PinnedBearing
                        : SuperconductingLevitationStatus.MeissnerLocked;
                }
                else
                {
                    node.Status = SuperconductingLevitationStatus.Quenched;
                }
            }

            // 5. Thermal runaway dissipation, ambient heat leak, eddy heating, & cryo cooling
            float quenchBurstKw = 0.0f;
            if (_pendingQuenchSpikeKj[i] > 0.001f)
            {
                float releaseKj = MathF.Min(_pendingQuenchSpikeKj[i], MathF.Max(18.0f, _pendingQuenchSpikeKj[i] * 5.0f) * FixedDeltaTime);
                _pendingQuenchSpikeKj[i] -= releaseKj;
                node.QuenchHeatSpikeKj += releaseKj;
                quenchBurstKw = releaseKj / FixedDeltaTime;

                if (unifiedField != null)
                {
                    int vx = (int)MathF.Floor(node.Position.X);
                    int vy = (int)MathF.Floor(node.Position.Y);
                    int vz = (int)MathF.Floor(node.Position.Z);
                    unifiedField.AddThermalEnthalpy(vx, vy, vz, releaseKj * 1000.0f);
                }

                if (fluxBus != null)
                {
                    float thermalMag = Math.Clamp(releaseKj * 0.12f, 1.2f, 18.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        thermalMag,
                        10.0f,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        SourcePillarId));

                    if (!wasQuenched)
                    {
                        float shockMag = Math.Clamp(1.5f + (effectiveFieldT * 0.45f), 1.5f, 12.0f);
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            shockMag,
                            9.0f,
                            microTickIndex,
                            CausalFluxKind.KineticShockwave,
                            SourcePillarId));
                    }
                }
            }

            // Active cryocooler rejects heat when energized (degrades if quenched or ambient is extreme)
            float baseCryoKw = node.IsEnergized != 0
                ? (CryoBaseCoolingKw + cryoSinkCoolingKw) * (node.Status == SuperconductingLevitationStatus.Quenched ? 0.55f : 1.0f)
                : 0.0f;
            float tempLiftPenalty = Math.Clamp(1.0f - (MathF.Max(0.0f, envTempK - 293.15f) / 900.0f), 0.25f, 1.25f);
            node.CoolingPowerKw = baseCryoKw * tempLiftPenalty;

            // Update status among active superconducting regimes
            if (node.IsEnergized != 0 && node.Status != SuperconductingLevitationStatus.Quenched)
            {
                float tempRatio = node.StatorTempK / MathF.Max(1.0f, node.CriticalTempTcK);
                float fieldRatio = node.CriticalFieldHcT > 0.001f ? effectiveFieldT / node.CriticalFieldHcT : 1.0f;
                if (tempRatio >= 0.85f || fieldRatio >= 0.85f || seismicStrainFlux >= 0.75f)
                {
                    node.Status = SuperconductingLevitationStatus.CriticalDrift;
                }
                else if (node.LoadMassKg > 15.0f || MathF.Abs(node.RotorSpinRadPerSec) > 0.25f)
                {
                    node.Status = SuperconductingLevitationStatus.PinnedBearing;
                }
                else
                {
                    node.Status = SuperconductingLevitationStatus.MeissnerLocked;
                }

                // Replenish stored magnetic energy smoothly while superconducting
                float targetMagEnergyKj = 1.8f * effectiveFieldT * effectiveFieldT;
                _storedMagneticEnergyKj[i] += (targetMagEnergyKj - _storedMagneticEnergyKj[i]) * Math.Clamp(2.0f * FixedDeltaTime, 0.0f, 1.0f);
            }

            // 6. Flux-pinning spring-damper levitation gap & magnetic drag dynamics
            float scStrength01 = ComputeSuperconductingStrength01(in node, effectiveFieldT);
            float effectiveMassKg = MathF.Max(MinLoadMassKg, node.LoadMassKg);
            float weightN = effectiveMassKg * GravityMps2;

            float fieldNorm = effectiveFieldT / DefaultAppliedFieldTesla;
            float stiffness = scStrength01 > 0.0f
                ? NominalPinningStiffnessNPerM * scStrength01 * Math.Clamp(0.45f + (0.55f * fieldNorm), 0.2f, 2.6f) * magneticOreBoost
                : 0.0f;

            // Clamp stiffness per unit mass for unconditional 2-substep 60Hz Euler stability
            float maxStableStiffness = 0.72f * effectiveMassKg / (FixedDeltaTime * FixedDeltaTime);
            stiffness = MathF.Min(stiffness, maxStableStiffness);
            node.PinningStiffnessNPerM = stiffness;

            // Critical-damped flux-pinning vertical damper + eddy drag
            float critDamper = stiffness > 0.0f ? 2.0f * 0.70f * MathF.Sqrt(stiffness * effectiveMassKg) : 0.0f;
            float eddyDamper = 18.0f + (12.0f * effectiveFieldT * (node.Status == SuperconductingLevitationStatus.Quenched ? 2.5f : 0.4f));
            float baselineHoverBiasN = BaselineRotorMassKg * GravityMps2 * scStrength01;

            float avgLevForceN = 0.0f;
            float avgDragN = 0.0f;
            const float SubDt = FixedDeltaTime * 0.5f;

            for (int sub = 0; sub < 2; sub++)
            {
                float displacementM = node.TargetGapMeters - node.LevitationGapMeters;
                float springForceN = scStrength01 > 0.0f
                    ? (stiffness * displacementM) + baselineHoverBiasN - (critDamper * node.VerticalVelocityMps)
                    : 0.0f;

                float clampedLiftN = MathF.Max(0.0f, springForceN);
                float verticalDragN = -eddyDamper * node.VerticalVelocityMps;
                float netForceN = clampedLiftN + verticalDragN - weightN;

                node.VerticalVelocityMps = Math.Clamp(
                    node.VerticalVelocityMps + ((netForceN / effectiveMassKg) * SubDt),
                    -30.0f,
                    30.0f);

                node.LevitationGapMeters += node.VerticalVelocityMps * SubDt;

                if (node.LevitationGapMeters <= 0.0f)
                {
                    float impactSpeed = -node.VerticalVelocityMps;
                    node.LevitationGapMeters = 0.0f;
                    if (impactSpeed > 0.25f)
                    {
                        node.VerticalVelocityMps = impactSpeed * 0.14f;
                        if (fluxBus != null && sub == 0)
                        {
                            float impactMag = Math.Clamp((effectiveMassKg * impactSpeed) * 0.02f, 0.25f, 9.0f);
                            fluxBus.Emit(CausalFluxQuantum.Create(
                                node.Position,
                                impactMag,
                                7.0f,
                                microTickIndex,
                                CausalFluxKind.KineticShockwave,
                                SourcePillarId));
                        }
                    }
                    else
                    {
                        node.VerticalVelocityMps = 0.0f;
                    }
                }
                else if (node.LevitationGapMeters > MaxTargetGapMeters * 1.6f)
                {
                    node.LevitationGapMeters = MaxTargetGapMeters * 1.6f;
                    if (node.VerticalVelocityMps > 0.0f)
                    {
                        node.VerticalVelocityMps = 0.0f;
                    }
                }

                avgLevForceN += clampedLiftN * 0.5f;
                avgDragN += MathF.Abs(verticalDragN) * 0.5f;
            }

            // Rotational magnetic drag (ultra-low when locked, elevated in CriticalDrift, braking eddy drag when Quenched)
            float spinAbs = MathF.Abs(node.RotorSpinRadPerSec);
            float spinDragCoeff = node.Status switch
            {
                SuperconductingLevitationStatus.MeissnerLocked => 0.004f,
                SuperconductingLevitationStatus.PinnedBearing => 0.012f,
                SuperconductingLevitationStatus.CriticalDrift => 0.28f,
                SuperconductingLevitationStatus.Quenched => 1.85f * MathF.Max(0.35f, effectiveFieldT),
                _ => 0.45f
            };
            float rotorDragTorqueNm = spinAbs * spinDragCoeff;
            if (spinAbs > 0.0001f)
            {
                float inertiaKgM2 = MathF.Max(0.5f, effectiveMassKg * 0.14f);
                float angularDecel = (rotorDragTorqueNm / inertiaKgM2) * FixedDeltaTime;
                float nextSpinAbs = MathF.Max(0.0f, spinAbs - angularDecel);
                node.RotorSpinRadPerSec = MathF.CopySign(nextSpinAbs, node.RotorSpinRadPerSec);
            }

            float rotationalDragN = rotorDragTorqueNm / 0.35f;
            float eddyHeatKw = (rotationalDragN * spinAbs * 0.0008f) +
                (node.Status == SuperconductingLevitationStatus.CriticalDrift ? 1.85f * effectiveFieldT * 0.15f : 0.0f);

            node.LevitationForceN = avgLevForceN;
            node.MagneticDragN = avgDragN + rotationalDragN;

            // 7. Integrate stator temperature & couple heat rejection back to UnifiedPotentialField
            float envLeakKw = envConductanceKwPerK * (envTempK - node.StatorTempK);
            float netHeatKw = envLeakKw + causalHeatKw + quenchBurstKw + eddyHeatKw - node.CoolingPowerKw;
            float deltaTempK = (netHeatKw / StatorThermalCapacityKjPerK) * FixedDeltaTime;
            node.StatorTempK = Math.Clamp(node.StatorTempK + deltaTempK, MinStatorTempK, MaxStatorTempK);

            if (unifiedField != null && node.IsEnergized != 0)
            {
                // Cryo-stage rejects warm exhaust enthalpy into adjacent UnifiedPotentialField cell;
                // quench enthalpy was already deposited above.
                float exhaustKj = MathF.Max(0.0f, node.CoolingPowerKw * 0.45f) * FixedDeltaTime;
                if (exhaustKj > 0.0001f)
                {
                    int vx = (int)MathF.Floor(node.Position.X);
                    int vy = (int)MathF.Floor(node.Position.Y);
                    int vz = (int)MathF.Floor(node.Position.Z);
                    unifiedField.AddThermalEnthalpy(vx, vy, vz, exhaustKj * 1000.0f);
                }
            }

            if (fluxBus != null && node.Status == SuperconductingLevitationStatus.Quenched && (microTickIndex % 15UL) == 0UL && node.StatorTempK > node.CriticalTempTcK + 15.0f)
            {
                float hotMag = Math.Clamp((node.StatorTempK - node.CriticalTempTcK) * 0.04f, 0.4f, 8.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    node.Position,
                    hotMag,
                    7.5f,
                    microTickIndex,
                    CausalFluxKind.Thermal,
                    SourcePillarId));
            }

            // 8. Accumulate snapshot telemetry
            switch (node.Status)
            {
                case SuperconductingLevitationStatus.MeissnerLocked: meissnerCount++; break;
                case SuperconductingLevitationStatus.PinnedBearing: pinnedCount++; break;
                case SuperconductingLevitationStatus.CriticalDrift: driftCount++; break;
                case SuperconductingLevitationStatus.Quenched: quenchedCount++; break;
                default: offlineCount++; break;
            }

            tempSumK += node.StatorTempK;
            if (node.StatorTempK < minTempK) minTempK = node.StatorTempK;
            if (node.StatorTempK > maxTempK) maxTempK = node.StatorTempK;
            gapSumM += node.LevitationGapMeters;
            totalLoadKg += node.LoadMassKg;
            totalLevForceN += node.LevitationForceN;
            totalMagDragN += node.MagneticDragN;
            hcSumT += node.CriticalFieldHcT;
            totalQuenchSpikeKj += node.QuenchHeatSpikeKj;
            totalCoolingKw += node.CoolingPowerKw;
        }

        _latestSnapshot = new SuperconductingLevitationSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            MeissnerLockedCount = meissnerCount,
            PinnedBearingCount = pinnedCount,
            CriticalDriftCount = driftCount,
            QuenchedCount = quenchedCount,
            OfflineCount = offlineCount,
            MeanStatorTempK = activeCount > 0 ? tempSumK / activeCount : DefaultStatorTempK,
            MinStatorTempK = activeCount > 0 ? minTempK : DefaultStatorTempK,
            MaxStatorTempK = activeCount > 0 ? maxTempK : DefaultStatorTempK,
            MeanLevitationGapM = activeCount > 0 ? gapSumM / activeCount : 0.0f,
            TotalLoadMassKg = totalLoadKg,
            TotalLevitationForceN = totalLevForceN,
            TotalMagneticDragN = totalMagDragN,
            MeanCriticalFieldHcT = activeCount > 0 ? hcSumT / activeCount : 0.0f,
            TotalQuenchHeatSpikeKj = totalQuenchSpikeKj,
            TotalCoolingPowerKw = totalCoolingKw,
            CoupledVoxelsStepped = coupledVoxelsTotal,
            CryoPipeNodesCoupled = cryoNodesCoupledTotal
        };

        PublishSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        SuperconductingLevitationSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.GlobalFieldScale = _globalFieldScale;
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeSuperconductingStrength01(in SuperconductingLevitationNode node, float effectiveFieldT)
    {
        if (node.IsEnergized == 0 || node.Status == SuperconductingLevitationStatus.Quenched || node.Status == SuperconductingLevitationStatus.Offline)
        {
            return 0.0f;
        }

        if (node.StatorTempK >= node.CriticalTempTcK || node.CriticalFieldHcT <= 0.001f)
        {
            return 0.0f;
        }

        float tRatio = node.StatorTempK / node.CriticalTempTcK;
        float thermalMargin = Math.Clamp(1.0f - (tRatio * tRatio), 0.0f, 1.0f);
        float fieldMargin = Math.Clamp(1.0f - (0.35f * (effectiveFieldT / MathF.Max(0.1f, node.CriticalFieldHcT))), 0.25f, 1.0f);
        float driftScale = node.Status == SuperconductingLevitationStatus.CriticalDrift ? 0.58f : 1.0f;

        return Math.Clamp(thermalMargin * fieldMargin * driftScale, 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindIndexById(ReadOnlySpan<SuperconductingLevitationNode> nodes, uint nodeId)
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
    private static void SampleCryoBrinePipeSink(
        in SuperconductingLevitationNode node,
        ReadOnlySpan<CryogenicBrinePipeNode> cryoNodes,
        out float coolingBonusKw,
        out int coupledCount)
    {
        coolingBonusKw = 0.0f;
        coupledCount = 0;
        if (cryoNodes.Length == 0)
        {
            return;
        }

        float maxRangeSq = CryoPipeCouplingRangeMeters * CryoPipeCouplingRangeMeters;
        for (int i = 0; i < cryoNodes.Length; i++)
        {
            ref readonly CryogenicBrinePipeNode pipe = ref cryoNodes[i];
            if (pipe.IsActive == 0 || pipe.IsBurst || pipe.MassFlowKgPerSec <= 0.05f)
            {
                continue;
            }

            float distSq = Vector3.DistanceSquared(node.Position, pipe.Position);
            if (distSq > maxRangeSq)
            {
                continue;
            }

            coupledCount++;
            float proximity = 1.0f - (MathF.Sqrt(distSq) / CryoPipeCouplingRangeMeters);
            float brineColdness01 = Math.Clamp((285.0f - pipe.BrineTempK) / 45.0f, 0.1f, 1.4f);
            float flowFactor = Math.Clamp(pipe.MassFlowKgPerSec / 2.4f, 0.2f, 1.5f);
            coolingBonusKw += 3.2f * proximity * brineColdness01 * flowFactor;
        }

        coolingBonusKw = Math.Clamp(coolingBonusKw, 0.0f, 14.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleVoxelAndUnifiedEnvironment(
        in SuperconductingLevitationNode node,
        IVoxelVolume? voxelVolume,
        UnifiedPotentialField? unifiedField,
        out float envTempK,
        out float envConductanceKwPerK,
        out float magneticOreBoost,
        out int voxelsSampled)
    {
        if (voxelVolume == null && unifiedField == null)
        {
            envTempK = AmbientCavernTempK;
            envConductanceKwPerK = 0.012f;
            magneticOreBoost = 1.0f;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int count = 0;
        int magmaCount = 0;
        int waterCount = 0;
        int iceCount = 0;
        int magneticCount = 0;
        float tempSumK = 0.0f;

        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    int vx = cx + dx;
                    int vy = cy + dy;
                    int vz = cz + dz;

                    if (unifiedField != null)
                    {
                        bool inField = unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState uCell);
                        if ((!inField || (uCell.Flags & (ushort)UnifiedCellFlags.InitializedFromVoxel) == 0) && voxelVolume != null)
                        {
                            Voxel vSeed = voxelVolume.GetVoxel(vx, vy, vz);
                            uCell = SeedUnifiedCellFromVoxel(in uCell, in vSeed, inField);
                            unifiedField.SetCell(vx, vy, vz, in uCell);
                        }
                        else if (!inField)
                        {
                            uCell = UnifiedCellState.CreateDefault();
                        }

                        count++;
                        float vTempK = uCell.TemperatureKelvin > 0.0f ? uCell.TemperatureKelvin : AmbientCavernTempK;
                        tempSumK += vTempK;

                        MaterialId mat = (MaterialId)uCell.MaterialIdRaw;
                        if (mat == MaterialId.LiquidMagma) magmaCount++;
                        else if (mat == MaterialId.LiquidWater) waterCount++;
                        else if (mat == MaterialId.SolidIce || mat == MaterialId.SolidSnow) iceCount++;
                        else if (mat == MaterialId.OreMagnetite || mat == MaterialId.OreSkyStone || mat == MaterialId.MalachorV) magneticCount++;
                    }
                    else if (voxelVolume != null)
                    {
                        Voxel v = voxelVolume.GetVoxel(vx, vy, vz);
                        count++;

                        float vTempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                        tempSumK += vTempK;

                        if (v.Material == MaterialId.LiquidMagma) magmaCount++;
                        else if (v.Material == MaterialId.LiquidWater) waterCount++;
                        else if (v.Material == MaterialId.SolidIce || v.Material == MaterialId.SolidSnow) iceCount++;
                        else if (v.Material == MaterialId.OreMagnetite || v.Material == MaterialId.OreSkyStone || v.Material == MaterialId.MalachorV) magneticCount++;
                    }
                }
            }
        }

        voxelsSampled = count;
        envTempK = count > 0 ? tempSumK / count : AmbientCavernTempK;
        envConductanceKwPerK = 0.011f
            + (magmaCount * 0.018f)
            + (waterCount * 0.006f)
            + (iceCount * 0.003f);
        magneticOreBoost = Math.Clamp(1.0f + (magneticCount * 0.06f), 1.0f, 1.35f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UnifiedCellState SeedUnifiedCellFromVoxel(in UnifiedCellState existing, in Voxel v, bool hadCell)
    {
        UnifiedCellState uCell = hadCell ? existing : UnifiedCellState.CreateDefault();
        uCell.MaterialIdRaw = (ushort)v.Material;
        uCell.Flags |= (ushort)(UnifiedCellFlags.Active | UnifiedCellFlags.InitializedFromVoxel);
        if (v.IsSolid) uCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

        if (v.IsFluid) uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;

        if (v.Material == MaterialId.LiquidWater && uCell.WaterMassKg <= 0.0f)
        {
            uCell.WaterMassKg = MathF.Max(1.0f, v.FluidSlider * 1000.0f);
            uCell.HydrostaticHeadMeters = uCell.WaterMassKg / 1000.0f;
        }

        uCell.SubstrateMoisture01 = Math.Clamp(v.Sliders.MoistureSlider, 0.0f, 1.0f);
        RawMaterialProperties matProps = MaterialRegistry.GetProperties(v.Material);
        uCell.ThermalConductivityWmk = v.IsFluid
            ? 0.6f
            : (v.IsSolid
                ? (matProps.Category == MaterialCategory.Liquid || (matProps.BreakShape == SingleVoxelBreakShape.IceShard && matProps.SolidDensity >= 700.0f) ? 2.22f : 2.5f)
                : 0.8f);

        float tempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
        float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, uCell.WaterMassKg) * 4184.0f);
        uCell.TemperatureKelvin = tempK;
        uCell.ThermalEnthalpyJ = (tempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
        return uCell;
    }
}
