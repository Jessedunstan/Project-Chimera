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
/// Operational and fault status of a <see cref="MagnetocaloricRegeneratorNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum MagnetocaloricRegeneratorStatus : byte
{
    Offline = 0,
    Magnetizing = 1,
    Demagnetizing = 2,
    Regenerating = 3,
    Quenched = 4
}

/// <summary>
/// Discrete phase of the 4-stroke Active Magnetic Regenerator (AMR) thermodynamic cycle.
/// </summary>
public enum MagnetocaloricCyclePhase : byte
{
    Magnetization = 0,
    HotBlow = 1,
    Demagnetization = 2,
    ColdBlow = 3
}

/// <summary>
/// Thermodynamic cycle mode executed by the Active Magnetic Regenerator (AMR).
/// </summary>
public enum MagnetocaloricCycleMode : byte
{
    Brayton = 0,
    Ericsson = 1
}

/// <summary>
/// Unmanaged magnetocaloric cryogenic regenerator node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="MagnetocaloricCryoRegeneratorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagnetocaloricRegeneratorNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 AxisDirection;
    public float TargetMagneticFieldT;
    public float AppliedMagneticFieldT;
    public float PreviousMagneticFieldT;
    public float CurieTempK;
    public float HotSinkTempK;
    public float MidCascadeTempK;
    public float ColdEndTempK;
    public float CoilTempK;
    public float EntropyDeltaJPerKgK;
    public float AdiabaticTempDeltaK;
    public float CoolingPowerKw;
    public float HotRejectionPowerKw;
    public float HysteresisLossKw;
    public float EddyLossKw;
    public float CascadeCarnotCop;
    public float CyclePhaseProgress01;
    public float CycleFrequencyHz;
    public float WheelAngleRad;
    public float WheelAngularVelRadPerSec;
    public float AlloyMassKg;
    public uint CoupledBrineNodeId;
    public MagnetocaloricRegeneratorStatus Status;
    public MagnetocaloricCyclePhase CyclePhase;
    public MagnetocaloricCycleMode CycleMode;
    public byte IsActive;

    /// <summary>Cold-end cryogenic regenerator temperature in Celsius.</summary>
    public readonly float ColdEndTempC => SimulationConstants.KelvinToCelsius(ColdEndTempK);

    /// <summary>Hot-side heat rejection sink temperature in Celsius.</summary>
    public readonly float HotSinkTempC => SimulationConstants.KelvinToCelsius(HotSinkTempK);

    /// <summary>True when the Gd-alloy cascade cold end has reached sub-40K cryogenic operation.</summary>
    public readonly bool IsSub40K => ColdEndTempK < 40.0f;

    /// <summary>True when the superconducting Helmholtz coil has experienced a thermal/magnetic quench.</summary>
    public readonly bool IsQuenched => Status == MagnetocaloricRegeneratorStatus.Quenched;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="MagnetocaloricCryoRegeneratorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagnetocaloricRegeneratorSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int MagnetizingCount;
    public int DemagnetizingCount;
    public int RegeneratingCount;
    public int QuenchedCount;
    public int Sub40KNodeCount;
    public float MeanColdEndTempK;
    public float MinColdEndTempK;
    public float MeanHotSinkTempK;
    public float MeanCoilTempK;
    public float PeakEntropyDeltaJPerKgK;
    public float TotalCoolingPowerKw;
    public float TotalLossesKw;
    public float MeanAppliedFieldT;
    public int CoupledVoxelsStepped;
    public int VoxelsFrozenCount;
    public int BrineCoupledCount;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class MagnetocaloricRegeneratorSnapshotBuffer
{
    public MagnetocaloricRegeneratorSnapshotFrame Summary;
    public readonly MagnetocaloricRegeneratorNode[] Nodes = new MagnetocaloricRegeneratorNode[MagnetocaloricCryoRegeneratorEngine.MaxNodes];
    public int NodeCount;
    public float GlobalFieldScale;
    public MagnetocaloricCycleMode DefaultCycleMode;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic magnetocaloric cryogenic regenerator engine.
/// Models Weiss-Curie magnetocaloric entropy change (<c>Delta S_M(T, H)</c> peaking near <c>T_C</c>),
/// Active Magnetic Regenerator (AMR) 4-phase Brayton/Ericsson thermo-magnetic cycles, multi-stage
/// Gd-alloy thermal cascade cooling down to sub-40 K, superconducting Helmholtz coil hysteresis and
/// eddy current losses with thermal quench protection, and coupled <see cref="UnifiedPotentialField"/>,
/// <see cref="IVoxelVolume"/>, <see cref="CryogenicBrinePipeEngine"/>, and <see cref="CausalFluxBus"/> physics.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class MagnetocaloricCryoRegeneratorEngine
{
    public const int MaxNodes = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const float DefaultMagneticFieldT = 9.0f;
    public const float MinMagneticFieldT = 0.0f;
    public const float MaxMagneticFieldT = 16.0f;
    public const float RemanentFieldT = 0.15f;
    public const float DefaultCurieTempK = 293.5f; // Pure Gd Curie point
    public const float MinCurieTempK = 35.0f;
    public const float MaxCurieTempK = 340.0f;
    public const float DefaultCycleFrequencyHz = 1.6f;
    public const float MinCycleFrequencyHz = 0.25f;
    public const float MaxCycleFrequencyHz = 6.0f;
    public const float DefaultAlloyMassKg = 14.0f;
    public const float MinCryoTempK = 18.0f;
    public const float Sub40KThresholdK = 40.0f;
    public const float NominalCoilTempK = 34.0f;
    public const float CoilQuenchTempK = 78.0f;
    public const float AmbientCavernTempK = 293.15f;

    private const float ReferenceFieldT = 5.0f;
    private const float ReferencePeakEntropyJPerKgK = 10.6f; // Gd-alloy ~10.6 J/(kg*K) at 5 T near T_C
    private const int SampleRadiusVoxels = 1;
    private const int MaxPhaseTransitionsPerNodePerTick = 2;
    private const float BrineCouplingRangeMeters = 12.0f;
    private const byte SourcePillarId = 14;

    private readonly ContiguousBuffer<MagnetocaloricRegeneratorNode> _nodes;
    private readonly float[] _phaseEnergyAccumulatorKj;
    private readonly MagnetocaloricRegeneratorSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<MagnetocaloricRegeneratorSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private float _globalFieldScale;
    private MagnetocaloricCycleMode _defaultCycleMode;
    private uint _nextNodeId;
    private MagnetocaloricRegeneratorSnapshotFrame _latestSnapshot;
    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private CryogenicBrinePipeEngine? _brineEngine;

    public MagnetocaloricCryoRegeneratorEngine()
    {
        _nodes = new ContiguousBuffer<MagnetocaloricRegeneratorNode>(MaxNodes);
        _phaseEnergyAccumulatorKj = new float[MaxNodes];

        _globalFieldScale = 1.0f;
        _defaultCycleMode = MagnetocaloricCycleMode.Brayton;
        _nextNodeId = 1u;

        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].GlobalFieldScale = _globalFieldScale;
        _snapshotBuffers[0].DefaultCycleMode = _defaultCycleMode;
        _snapshotBuffer = new DoubleBufferedSnapshot<MagnetocaloricRegeneratorSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodes.Count;
    public float GlobalFieldScale => _globalFieldScale;
    public MagnetocaloricCycleMode DefaultCycleMode => _defaultCycleMode;
    public MagnetocaloricRegeneratorSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<MagnetocaloricRegeneratorSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<MagnetocaloricRegeneratorNode> Nodes => _nodes.AsReadOnlySpan();
    public UnifiedPotentialField? UnifiedField => _unifiedField;

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for cross-pillar thermal emission
    /// and thermal/seismic strain sampling.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> so cryogenic enthalpy extraction
    /// and voxel phase commits route through Cluster 1 instead of uncoupled <see cref="IVoxelVolume.SetVoxel"/> bypasses.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField)
    {
        _unifiedField = unifiedField;
    }

    /// <summary>
    /// Attaches or detaches an optional <see cref="CryogenicBrinePipeEngine"/> for hot-end heat rejection
    /// and secondary sub-cooled loop coupling.
    /// </summary>
    public void AttachBrinePipeEngine(CryogenicBrinePipeEngine? brineEngine)
    {
        _brineEngine = brineEngine;
    }

    /// <summary>
    /// Computes the Weiss-Curie magnetic entropy change magnitude <c>|Delta S_M(T, H)|</c> in J/(kg*K)
    /// for a single ferromagnetic stage with Curie temperature <paramref name="curieTempK"/>.
    /// Follows Oesterreicher-Parker mean-field scaling (<c>H^(2/3)</c>) with field-broadened peak centered at <c>T_C</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeWeissCurieEntropyDeltaJPerKgK(
        float tempK,
        float magneticFieldT,
        float curieTempK = DefaultCurieTempK)
    {
        float safeH = float.IsFinite(magneticFieldT)
            ? Math.Clamp(magneticFieldT, 0.0f, MaxMagneticFieldT)
            : 0.0f;
        if (safeH <= 1e-4f)
        {
            return 0.0f;
        }

        float safeTc = float.IsFinite(curieTempK)
            ? Math.Clamp(curieTempK, MinCurieTempK, MaxCurieTempK)
            : DefaultCurieTempK;

        float safeT = float.IsFinite(tempK)
            ? Math.Clamp(tempK, MinCryoTempK, 1200.0f)
            : safeTc;

        float fieldRatio = safeH / ReferenceFieldT;
        float peakDeltaS = ReferencePeakEntropyJPerKgK * MathF.Pow(fieldRatio, 2.0f / 3.0f);

        // Weiss mean-field transition width broadens slightly with applied field H
        float sigmaK = Math.Clamp((0.085f * safeTc) + (1.65f * safeH), 10.0f, 65.0f);
        float diff = safeT - safeTc;
        float gaussianWing = MathF.Exp(-(diff * diff) / (2.0f * sigmaK * sigmaK));

        // Ferromagnetic asymmetry below Tc vs paramagnetic Curie-Weiss tail above Tc
        float asymmetry = safeT > safeTc
            ? 1.0f / (1.0f + (0.012f * (safeT - safeTc)))
            : 0.88f + (0.12f * MathF.Exp(-(safeTc - safeT) / MathF.Max(15.0f, sigmaK)));

        return MathF.Max(0.0f, peakDeltaS * gaussianWing * asymmetry);
    }

    /// <summary>
    /// Computes the effective multi-stage Gd-alloy thermal cascade magnetocaloric entropy delta in J/(kg*K)
    /// spanning Gd (<c>T_C</c>), GdTb (~0.73 <c>T_C</c>), GdDy (~0.44 <c>T_C</c>), and ErCo2 (~38 K).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCascadeEntropyDeltaJPerKgK(
        float hotTempK,
        float midTempK,
        float coldTempK,
        float magneticFieldT,
        float baseCurieTempK = DefaultCurieTempK)
    {
        float safeTc1 = float.IsFinite(baseCurieTempK)
            ? Math.Clamp(baseCurieTempK, MinCurieTempK, MaxCurieTempK)
            : DefaultCurieTempK;
        float tc2 = MathF.Max(MinCurieTempK, safeTc1 * 0.73f);
        float tc3 = MathF.Max(MinCurieTempK, safeTc1 * 0.44f);
        float tc4 = 38.0f;

        float ds1 = ComputeWeissCurieEntropyDeltaJPerKgK(hotTempK, magneticFieldT, safeTc1);
        float ds2 = ComputeWeissCurieEntropyDeltaJPerKgK((hotTempK + midTempK) * 0.5f, magneticFieldT, tc2);
        float ds3 = ComputeWeissCurieEntropyDeltaJPerKgK((midTempK + coldTempK) * 0.5f, magneticFieldT, tc3);
        float ds4 = ComputeWeissCurieEntropyDeltaJPerKgK(coldTempK, magneticFieldT, tc4);

        return (0.28f * ds1) + (0.26f * ds2) + (0.24f * ds3) + (0.22f * ds4);
    }

    /// <summary>
    /// Computes Debye-modulated specific heat <c>C_p(T)</c> in J/(kg*K) and resulting adiabatic
    /// temperature change <c>Delta T_ad = T * |Delta S_M| / C_p(T)</c> in Kelvin.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeAdiabaticTempDeltaK(float tempK, float absEntropyDeltaJPerKgK)
    {
        float safeT = float.IsFinite(tempK) ? Math.Clamp(tempK, MinCryoTempK, 1200.0f) : AmbientCavernTempK;
        float safeDs = float.IsFinite(absEntropyDeltaJPerKgK) ? MathF.Max(0.0f, absEntropyDeltaJPerKgK) : 0.0f;

        // Gd lattice Debye temperature ~173 K: Cp drops from ~236 J/(kg*K) at 293 K to ~36 J/(kg*K) near 35 K
        float debyeNorm = Math.Clamp(safeT / 173.0f, 0.14f, 1.8f);
        float cpJPerKgK = Math.Clamp(28.0f + (208.0f * (debyeNorm / (0.35f + debyeNorm))), 30.0f, 340.0f);

        return Math.Clamp((safeT * safeDs) / cpJPerKgK, 0.0f, 28.0f);
    }

    /// <summary>
    /// Registers a magnetocaloric cryogenic regenerator at <paramref name="position"/>.
    /// Returns the 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxNodes"/> is reached.
    /// </summary>
    public uint RegisterRegenerator(
        Vector3 position,
        Vector3 axisDirection = default,
        float targetMagneticFieldT = DefaultMagneticFieldT,
        float curieTempK = DefaultCurieTempK,
        float cycleFrequencyHz = DefaultCycleFrequencyHz,
        MagnetocaloricCycleMode cycleMode = MagnetocaloricCycleMode.Brayton,
        float initialTempK = AmbientCavernTempK,
        float alloyMassKg = DefaultAlloyMassKg)
    {
        if (_nodes.Count >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        Vector3 safeAxis = new(
            float.IsFinite(axisDirection.X) ? axisDirection.X : 0.0f,
            float.IsFinite(axisDirection.Y) ? axisDirection.Y : 0.0f,
            float.IsFinite(axisDirection.Z) ? axisDirection.Z : 1.0f);
        if (safeAxis.LengthSquared() < 1e-6f)
        {
            safeAxis = Vector3.UnitZ;
        }
        else
        {
            safeAxis = Vector3.Normalize(safeAxis);
        }

        float safeField = float.IsFinite(targetMagneticFieldT)
            ? Math.Clamp(targetMagneticFieldT, MinMagneticFieldT, MaxMagneticFieldT)
            : DefaultMagneticFieldT;

        float safeTc = float.IsFinite(curieTempK)
            ? Math.Clamp(curieTempK, MinCurieTempK, MaxCurieTempK)
            : DefaultCurieTempK;

        float safeFreq = float.IsFinite(cycleFrequencyHz)
            ? Math.Clamp(cycleFrequencyHz, MinCycleFrequencyHz, MaxCycleFrequencyHz)
            : DefaultCycleFrequencyHz;

        float safeInitT = float.IsFinite(initialTempK)
            ? Math.Clamp(initialTempK, MinCryoTempK, 650.0f)
            : AmbientCavernTempK;

        float safeMass = float.IsFinite(alloyMassKg)
            ? Math.Clamp(alloyMassKg, 2.0f, 100.0f)
            : DefaultAlloyMassKg;

        uint id = _nextNodeId++;
        int slot = _nodes.Count;
        _phaseEnergyAccumulatorKj[slot] = 0.0f;

        _nodes.Add(new MagnetocaloricRegeneratorNode
        {
            NodeId = id,
            Position = safePos,
            AxisDirection = safeAxis,
            TargetMagneticFieldT = safeField,
            AppliedMagneticFieldT = RemanentFieldT,
            PreviousMagneticFieldT = RemanentFieldT,
            CurieTempK = safeTc,
            HotSinkTempK = safeInitT,
            MidCascadeTempK = MathF.Max(MinCryoTempK, safeInitT * 0.72f),
            ColdEndTempK = MathF.Max(MinCryoTempK, safeInitT * 0.45f),
            CoilTempK = NominalCoilTempK,
            EntropyDeltaJPerKgK = 0.0f,
            AdiabaticTempDeltaK = 0.0f,
            CoolingPowerKw = 0.0f,
            HotRejectionPowerKw = 0.0f,
            HysteresisLossKw = 0.0f,
            EddyLossKw = 0.0f,
            CascadeCarnotCop = 0.0f,
            CyclePhaseProgress01 = 0.0f,
            CycleFrequencyHz = safeFreq,
            WheelAngleRad = 0.0f,
            WheelAngularVelRadPerSec = safeFreq * MathF.Tau,
            AlloyMassKg = safeMass,
            CoupledBrineNodeId = 0u,
            Status = safeField > RemanentFieldT ? MagnetocaloricRegeneratorStatus.Magnetizing : MagnetocaloricRegeneratorStatus.Offline,
            CyclePhase = MagnetocaloricCyclePhase.Magnetization,
            CycleMode = cycleMode,
            IsActive = 1
        });

        return id;
    }

    public bool SetNodeMagneticFieldT(uint nodeId, float targetFieldT)
    {
        if (!float.IsFinite(targetFieldT))
        {
            return false;
        }

        Span<MagnetocaloricRegeneratorNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].TargetMagneticFieldT = Math.Clamp(targetFieldT, MinMagneticFieldT, MaxMagneticFieldT);
        return true;
    }

    public void SetGlobalFieldScale(float scale)
    {
        if (!float.IsFinite(scale))
        {
            return;
        }

        _globalFieldScale = Math.Clamp(scale, 0.0f, 2.0f);
    }

    public bool SetCycleMode(uint nodeId, MagnetocaloricCycleMode mode)
    {
        Span<MagnetocaloricRegeneratorNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].CycleMode = mode;
        return true;
    }

    public void SetAllCycleModes(MagnetocaloricCycleMode mode)
    {
        _defaultCycleMode = mode;
        Span<MagnetocaloricRegeneratorNode> nodes = _nodes.AsSpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i].CycleMode = mode;
        }
    }

    public bool SetCycleFrequencyHz(uint nodeId, float freqHz)
    {
        if (!float.IsFinite(freqHz))
        {
            return false;
        }

        Span<MagnetocaloricRegeneratorNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].CycleFrequencyHz = Math.Clamp(freqHz, MinCycleFrequencyHz, MaxCycleFrequencyHz);
        return true;
    }

    public bool SetNodeOnline(uint nodeId, bool online)
    {
        Span<MagnetocaloricRegeneratorNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        ref MagnetocaloricRegeneratorNode node = ref nodes[idx];
        if (!online)
        {
            node.Status = MagnetocaloricRegeneratorStatus.Offline;
            node.CoolingPowerKw = 0.0f;
            node.WheelAngularVelRadPerSec = 0.0f;
        }
        else if (node.Status == MagnetocaloricRegeneratorStatus.Offline)
        {
            node.Status = MagnetocaloricRegeneratorStatus.Magnetizing;
            node.CyclePhase = MagnetocaloricCyclePhase.Magnetization;
            node.CyclePhaseProgress01 = 0.0f;
        }

        return true;
    }

    /// <summary>
    /// Recovers a quenched Helmholtz coil back to nominal superconducting cryo-shielded state.
    /// </summary>
    public bool RecoverQuenchedNode(uint nodeId)
    {
        Span<MagnetocaloricRegeneratorNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        ref MagnetocaloricRegeneratorNode node = ref nodes[idx];
        node.CoilTempK = NominalCoilTempK;
        node.AppliedMagneticFieldT = RemanentFieldT;
        node.PreviousMagneticFieldT = RemanentFieldT;
        node.CyclePhase = MagnetocaloricCyclePhase.Magnetization;
        node.CyclePhaseProgress01 = 0.0f;
        node.Status = node.TargetMagneticFieldT > RemanentFieldT
            ? MagnetocaloricRegeneratorStatus.Magnetizing
            : MagnetocaloricRegeneratorStatus.Offline;
        return true;
    }

    /// <summary>
    /// Recovers all quenched nodes and resets thermal cascades to ambient pre-chill.
    /// </summary>
    public int ResetAllNodesThermalState()
    {
        Span<MagnetocaloricRegeneratorNode> nodes = _nodes.AsSpan();
        int resetCount = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            nodes[i].CoilTempK = NominalCoilTempK;
            nodes[i].HotSinkTempK = AmbientCavernTempK;
            nodes[i].MidCascadeTempK = AmbientCavernTempK * 0.72f;
            nodes[i].ColdEndTempK = AmbientCavernTempK * 0.48f;
            nodes[i].AppliedMagneticFieldT = RemanentFieldT;
            nodes[i].PreviousMagneticFieldT = RemanentFieldT;
            nodes[i].CyclePhase = MagnetocaloricCyclePhase.Magnetization;
            nodes[i].CyclePhaseProgress01 = 0.0f;
            nodes[i].Status = nodes[i].TargetMagneticFieldT > RemanentFieldT
                ? MagnetocaloricRegeneratorStatus.Magnetizing
                : MagnetocaloricRegeneratorStatus.Offline;
            _phaseEnergyAccumulatorKj[i] = 0.0f;
            resetCount++;
        }

        return resetCount;
    }

    public bool TryGetNode(uint nodeId, out MagnetocaloricRegeneratorNode node)
    {
        ReadOnlySpan<MagnetocaloricRegeneratorNode> nodes = _nodes.AsReadOnlySpan();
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

    public int CopyNodesTo(Span<MagnetocaloricRegeneratorNode> destination)
    {
        ReadOnlySpan<MagnetocaloricRegeneratorNode> nodes = _nodes.AsReadOnlySpan();
        int count = Math.Min(nodes.Length, destination.Length);
        nodes.Slice(0, count).CopyTo(destination);
        return count;
    }

    public MagnetocaloricRegeneratorSnapshotFrame ReadSnapshot() => _snapshotBuffer.Current.Summary;

    public bool TryGetSnapshot(out MagnetocaloricRegeneratorSnapshotFrame frame)
    {
        MagnetocaloricRegeneratorSnapshotBuffer current = _snapshotBuffer.Current;
        frame = current.Summary;
        return current.Initialized;
    }

    public void Reset()
    {
        _nodes.Clear();
        Array.Clear(_phaseEnergyAccumulatorKj, 0, _phaseEnergyAccumulatorKj.Length);
        _nextNodeId = 1u;
        _latestSnapshot = default;
        PublishSnapshotLocked();
    }

    /// <summary>
    /// Advances all registered magnetocaloric regenerators by one deterministic 60 Hz tick,
    /// coupling with <see cref="UnifiedPotentialField"/>, <see cref="IVoxelVolume"/>,
    /// optional <see cref="CryogenicBrinePipeEngine"/>, and <see cref="CausalFluxBus"/>.
    /// Zero steady-state heap allocations.
    /// </summary>
    public MagnetocaloricRegeneratorSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        CausalFluxBus? fluxBus = null,
        UnifiedPotentialField? unifiedField = null,
        CryogenicBrinePipeEngine? brineEngine = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;
        brineEngine ??= _brineEngine;

        Span<MagnetocaloricRegeneratorNode> nodes = _nodes.AsSpan();
        int len = nodes.Length;

        int activeCount = 0;
        int magnetizingCount = 0;
        int demagnetizingCount = 0;
        int regeneratingCount = 0;
        int quenchedCount = 0;
        int sub40KCount = 0;
        int coupledVoxels = 0;
        int frozenVoxels = 0;
        int brineCoupledCount = 0;

        float coldSumK = 0.0f;
        float minColdK = float.MaxValue;
        float hotSumK = 0.0f;
        float coilSumK = 0.0f;
        float peakAbsDeltaS = 0.0f;
        float totalCoolingKw = 0.0f;
        float totalLossesKw = 0.0f;
        float fieldSumT = 0.0f;

        ReadOnlySpan<CryogenicBrinePipeNode> brineNodes = brineEngine != null
            ? brineEngine.Nodes
            : ReadOnlySpan<CryogenicBrinePipeNode>.Empty;

        for (int i = 0; i < len; i++)
        {
            ref MagnetocaloricRegeneratorNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }

            activeCount++;

            // 1. Environment & UnifiedPotentialField / IVoxelVolume sampling
            SampleAndCoupleVoxelNeighborhood(
                ref node,
                ref _phaseEnergyAccumulatorKj[i],
                microTickIndex,
                voxelVolume,
                unifiedField,
                out float envTempK,
                out float envConductanceKwPerK,
                out int voxelsSampled,
                out int newlyFrozen);

            coupledVoxels += voxelsSampled;
            frozenVoxels += newlyFrozen;

            // 2. Optional CryogenicBrinePipeEngine hot-sink coupling
            bool hasBrineCoupling = TryFindNearestBrineNode(brineNodes, node.Position, out CryogenicBrinePipeNode brineNode);
            node.CoupledBrineNodeId = hasBrineCoupling ? brineNode.NodeId : 0u;
            if (hasBrineCoupling)
            {
                brineCoupledCount++;
            }

            float sinkAnchorTempK = hasBrineCoupling
                ? (0.65f * brineNode.BrineTempK) + (0.35f * envTempK)
                : envTempK;

            // 3. CausalFluxBus sampling (Thermal load + SeismicStrain coil disturbance)
            float externalThermalFlux = 0.0f;
            float seismicStrainFlux = 0.0f;
            if (fluxBus != null)
            {
                externalThermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                seismicStrainFlux = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, microTickIndex);
            }

            float safeThermalLoad = float.IsFinite(externalThermalFlux) && externalThermalFlux > 0.0f
                ? Math.Clamp(externalThermalFlux, 0.0f, 40.0f)
                : 0.0f;
            float safeSeismicStrain = float.IsFinite(seismicStrainFlux) && seismicStrainFlux > 0.0f
                ? Math.Clamp(seismicStrainFlux, 0.0f, 25.0f)
                : 0.0f;

            node.PreviousMagneticFieldT = node.AppliedMagneticFieldT;
            float effectiveTargetB = Math.Clamp(node.TargetMagneticFieldT * _globalFieldScale, 0.0f, MaxMagneticFieldT);

            if (node.Status == MagnetocaloricRegeneratorStatus.Quenched)
            {
                // Inductive energy dump during superconducting quench
                float collapsedB = MathF.Max(0.0f, node.AppliedMagneticFieldT - (node.AppliedMagneticFieldT * 4.5f * FixedDeltaTime));
                float dBdt = (collapsedB - node.PreviousMagneticFieldT) / FixedDeltaTime;
                node.AppliedMagneticFieldT = collapsedB;
                node.EddyLossKw = Math.Clamp(0.012f * dBdt * dBdt, 0.0f, 80.0f);
                node.HysteresisLossKw = 0.0f;
                node.CoolingPowerKw = 0.0f;
                node.HotRejectionPowerKw = node.EddyLossKw;
                node.EntropyDeltaJPerKgK = 0.0f;
                node.AdiabaticTempDeltaK = 0.0f;
                node.CascadeCarnotCop = 0.0f;
                node.WheelAngularVelRadPerSec *= Math.Clamp(1.0f - (2.2f * FixedDeltaTime), 0.0f, 1.0f);
                node.WheelAngleRad = WrapAngleRad(node.WheelAngleRad + (node.WheelAngularVelRadPerSec * FixedDeltaTime));

                // Quench heats coil & warms cryo cascade back toward ambient
                float quenchHeatKw = node.EddyLossKw + 1.5f;
                node.CoilTempK = Math.Clamp(node.CoilTempK + (quenchHeatKw * 0.45f * FixedDeltaTime) - ((node.CoilTempK - AmbientCavernTempK) * 0.04f * FixedDeltaTime), MinCryoTempK, 420.0f);
                node.ColdEndTempK += (sinkAnchorTempK - node.ColdEndTempK) * Math.Clamp(0.28f * FixedDeltaTime, 0.0f, 1.0f);
                node.MidCascadeTempK += (sinkAnchorTempK - node.MidCascadeTempK) * Math.Clamp(0.25f * FixedDeltaTime, 0.0f, 1.0f);
                node.HotSinkTempK += (sinkAnchorTempK - node.HotSinkTempK) * Math.Clamp(0.35f * FixedDeltaTime, 0.0f, 1.0f);

                if (unifiedField != null && quenchHeatKw > 0.05f)
                {
                    unifiedField.AddThermalEnthalpy(
                        (int)MathF.Floor(node.Position.X),
                        (int)MathF.Floor(node.Position.Y),
                        (int)MathF.Floor(node.Position.Z),
                        quenchHeatKw * 1000.0f * FixedDeltaTime);
                }
            }
            else if (effectiveTargetB <= RemanentFieldT + 0.05f || node.Status == MagnetocaloricRegeneratorStatus.Offline)
            {
                node.Status = MagnetocaloricRegeneratorStatus.Offline;
                node.AppliedMagneticFieldT += (RemanentFieldT - node.AppliedMagneticFieldT) * Math.Clamp(3.0f * FixedDeltaTime, 0.0f, 1.0f);
                node.CoolingPowerKw = 0.0f;
                node.HotRejectionPowerKw = 0.0f;
                node.HysteresisLossKw = 0.0f;
                node.EddyLossKw = 0.0f;
                node.EntropyDeltaJPerKgK = 0.0f;
                node.AdiabaticTempDeltaK = 0.0f;
                node.CascadeCarnotCop = 0.0f;
                node.WheelAngularVelRadPerSec *= Math.Clamp(1.0f - (3.0f * FixedDeltaTime), 0.0f, 1.0f);
                node.WheelAngleRad = WrapAngleRad(node.WheelAngleRad + (node.WheelAngularVelRadPerSec * FixedDeltaTime));

                node.ColdEndTempK += (sinkAnchorTempK - node.ColdEndTempK) * Math.Clamp(0.18f * FixedDeltaTime, 0.0f, 1.0f);
                node.MidCascadeTempK += (sinkAnchorTempK - node.MidCascadeTempK) * Math.Clamp(0.18f * FixedDeltaTime, 0.0f, 1.0f);
                node.HotSinkTempK += (sinkAnchorTempK - node.HotSinkTempK) * Math.Clamp(0.25f * FixedDeltaTime, 0.0f, 1.0f);
                node.CoilTempK += (NominalCoilTempK - node.CoilTempK) * Math.Clamp(0.25f * FixedDeltaTime, 0.0f, 1.0f);
            }
            else
            {
                // 4. Active Magnetic Regenerator (AMR) 4-phase Brayton / Ericsson cycle
                float strokeRate = node.CycleFrequencyHz * 4.0f * FixedDeltaTime;
                node.CyclePhaseProgress01 += strokeRate;
                while (node.CyclePhaseProgress01 >= 1.0f)
                {
                    node.CyclePhaseProgress01 -= 1.0f;
                    node.CyclePhase = (MagnetocaloricCyclePhase)(((int)node.CyclePhase + 1) & 3);
                }

                float lowB = RemanentFieldT;
                float highB = effectiveTargetB;
                float p = node.CyclePhaseProgress01;

                // Continuous Gd-alloy cascade regenerator wheel rotation synchronized with cycle frequency
                float targetWheelVel = node.CycleFrequencyHz * MathF.Tau;
                node.WheelAngularVelRadPerSec += (targetWheelVel - node.WheelAngularVelRadPerSec) * Math.Clamp(4.0f * FixedDeltaTime, 0.0f, 1.0f);
                node.WheelAngleRad = WrapAngleRad(node.WheelAngleRad + (node.WheelAngularVelRadPerSec * FixedDeltaTime));

                float absCascadeDeltaS = ComputeCascadeEntropyDeltaJPerKgK(
                    node.HotSinkTempK,
                    node.MidCascadeTempK,
                    node.ColdEndTempK,
                    MathF.Max(highB, node.AppliedMagneticFieldT),
                    node.CurieTempK);

                float midStageTemp = 0.5f * (node.HotSinkTempK + node.ColdEndTempK);
                float deltaTAd = ComputeAdiabaticTempDeltaK(midStageTemp, absCascadeDeltaS);
                node.AdiabaticTempDeltaK = deltaTAd;

                // Ericsson cycle uses isothermal field ramps (partial simultaneous regeneration),
                // whereas Brayton uses pure adiabatic field ramps + isofield regenerator blows.
                float ericssonRampFactor = node.CycleMode == MagnetocaloricCycleMode.Ericsson ? 0.35f : 0.0f;
                float ericssonRegenScale = node.CycleMode == MagnetocaloricCycleMode.Ericsson ? 1.08f : 1.0f;

                float phaseCoolingKw = 0.0f;
                float phaseRejectionKw = 0.0f;

                switch (node.CyclePhase)
                {
                    case MagnetocaloricCyclePhase.Magnetization:
                    {
                        node.Status = MagnetocaloricRegeneratorStatus.Magnetizing;
                        node.AppliedMagneticFieldT = lowB + ((highB - lowB) * p);
                        node.EntropyDeltaJPerKgK = -absCascadeDeltaS * (0.25f + (0.75f * p));
                        // Magnetization heats the Gd matrix; Ericsson rejects part isothermally
                        node.HotSinkTempK += (deltaTAd * 0.14f * (1.0f + ericssonRampFactor) * FixedDeltaTime);
                        phaseRejectionKw = (node.AlloyMassKg * absCascadeDeltaS * node.HotSinkTempK * 0.001f) * ericssonRampFactor;
                        break;
                    }

                    case MagnetocaloricCyclePhase.HotBlow:
                    {
                        node.Status = MagnetocaloricRegeneratorStatus.Regenerating;
                        node.AppliedMagneticFieldT = highB;
                        node.EntropyDeltaJPerKgK = -absCascadeDeltaS * (1.0f - (0.35f * p));
                        // Hot blow rejects magnetization enthalpy to sink / brine loop
                        float hotRejectDeltaK = MathF.Max(0.0f, node.HotSinkTempK - sinkAnchorTempK);
                        phaseRejectionKw = (0.85f * deltaTAd * node.AlloyMassKg * node.CycleFrequencyHz * 0.055f) + (hotRejectDeltaK * 0.25f);
                        node.HotSinkTempK += (sinkAnchorTempK - node.HotSinkTempK) * Math.Clamp(1.8f * FixedDeltaTime, 0.0f, 1.0f);
                        break;
                    }

                    case MagnetocaloricCyclePhase.Demagnetization:
                    {
                        node.Status = MagnetocaloricRegeneratorStatus.Demagnetizing;
                        node.AppliedMagneticFieldT = highB - ((highB - lowB) * p);
                        node.EntropyDeltaJPerKgK = absCascadeDeltaS * (0.25f + (0.75f * p));

                        // Adiabatic demagnetization drops Gd-alloy cascade temperatures across all 4 stages
                        float coolingStepK = deltaTAd * node.CycleFrequencyHz * ericssonRegenScale * 0.42f * FixedDeltaTime;
                        node.MidCascadeTempK = Math.Clamp(node.MidCascadeTempK - (coolingStepK * 1.15f), MinCryoTempK, 650.0f);
                        node.ColdEndTempK = Math.Clamp(node.ColdEndTempK - (coolingStepK * 1.45f), MinCryoTempK, 650.0f);
                        phaseCoolingKw = (node.AlloyMassKg * absCascadeDeltaS * node.ColdEndTempK * node.CycleFrequencyHz * 0.0022f) * ericssonRampFactor;
                        break;
                    }

                    case MagnetocaloricCyclePhase.ColdBlow:
                    default:
                    {
                        node.Status = MagnetocaloricRegeneratorStatus.Regenerating;
                        node.AppliedMagneticFieldT = lowB;
                        node.EntropyDeltaJPerKgK = absCascadeDeltaS * (1.0f - (0.35f * p));

                        // Cold blow transfers sub-40K cascade refrigeration to cold load & regenerator matrix
                        float stageCouplingRate = Math.Clamp(1.35f * ericssonRegenScale * FixedDeltaTime, 0.0f, 0.45f);
                        float midTarget = (0.45f * node.HotSinkTempK) + (0.55f * node.ColdEndTempK) - (0.35f * deltaTAd);
                        node.MidCascadeTempK += (MathF.Max(MinCryoTempK, midTarget) - node.MidCascadeTempK) * stageCouplingRate;

                        float theoreticalColdLiftK = deltaTAd * (0.55f + (0.12f * highB)) * ericssonRegenScale;
                        float cascadeFloorK = MathF.Max(MinCryoTempK, 19.5f + MathF.Max(0.0f, sinkAnchorTempK - 293.15f) * 0.14f - (highB * 0.35f));
                        float targetColdK = MathF.Max(cascadeFloorK, node.ColdEndTempK - (theoreticalColdLiftK * 0.32f));
                        node.ColdEndTempK += (targetColdK - node.ColdEndTempK) * Math.Clamp(1.45f * FixedDeltaTime, 0.0f, 0.45f);

                        phaseCoolingKw = MathF.Max(0.25f, node.AlloyMassKg * absCascadeDeltaS * node.CycleFrequencyHz * 0.018f * ericssonRegenScale);
                        break;
                    }
                }

                // 5. Superconducting Helmholtz coil hysteresis & eddy current losses
                float dBdt = (node.AppliedMagneticFieldT - node.PreviousMagneticFieldT) / FixedDeltaTime;
                float strayWheelEddy = 0.00018f * node.WheelAngularVelRadPerSec * node.WheelAngularVelRadPerSec * node.AppliedMagneticFieldT;
                node.EddyLossKw = Math.Clamp((0.0014f * dBdt * dBdt) + strayWheelEddy, 0.0f, 25.0f);
                node.HysteresisLossKw = Math.Clamp(0.042f * node.CycleFrequencyHz * MathF.Pow(highB, 1.6f) * (node.AlloyMassKg / DefaultAlloyMassKg), 0.0f, 25.0f);

                float totalNodeLossKw = node.EddyLossKw + node.HysteresisLossKw;

                // Continuous thermal coupling & parasitic heat leak into cold end
                float parasiticLeakKw = (envConductanceKwPerK * 0.04f * MathF.Max(0.0f, envTempK - node.ColdEndTempK))
                                      + (safeThermalLoad * 0.08f)
                                      + (totalNodeLossKw * 0.06f);
                float netColdWarmingK = (parasiticLeakKw / MathF.Max(2.0f, node.AlloyMassKg * 0.22f)) * FixedDeltaTime;
                node.ColdEndTempK = Math.Clamp(node.ColdEndTempK + netColdWarmingK, MinCryoTempK, 650.0f);

                // Continuous cascade cooling power average
                float instantCoolingKw = MathF.Max(phaseCoolingKw, node.AlloyMassKg * absCascadeDeltaS * node.CycleFrequencyHz * 0.011f);
                node.CoolingPowerKw += (instantCoolingKw - node.CoolingPowerKw) * Math.Clamp(4.0f * FixedDeltaTime, 0.0f, 1.0f);

                float instantRejectKw = MathF.Max(phaseRejectionKw, node.CoolingPowerKw + totalNodeLossKw);
                node.HotRejectionPowerKw += (instantRejectKw - node.HotRejectionPowerKw) * Math.Clamp(4.0f * FixedDeltaTime, 0.0f, 1.0f);

                float tempSpanK = MathF.Max(5.0f, node.HotSinkTempK - node.ColdEndTempK);
                float carnotLimit = node.ColdEndTempK / tempSpanK;
                node.CascadeCarnotCop = Math.Clamp(
                    node.CoolingPowerKw / MathF.Max(0.05f, totalNodeLossKw + (node.CoolingPowerKw / MathF.Max(0.15f, carnotLimit * 0.45f))),
                    0.0f,
                    12.0f);

                // Coil temperature dynamics: eddy + hysteresis + seismic strain vs cryo-shielding
                float coilHeatLoadKw = (totalNodeLossKw * 0.35f) + (safeSeismicStrain * 0.24f) + (safeThermalLoad * 0.06f);
                float cryoShieldCoolingKw = MathF.Max(0.0f, (node.CoilTempK - MathF.Max(NominalCoilTempK, node.ColdEndTempK * 0.85f)) * 0.22f);
                float coilNetDeltaK = ((coilHeatLoadKw - cryoShieldCoolingKw) * 0.42f) * FixedDeltaTime;
                node.CoilTempK = Math.Clamp(node.CoilTempK + coilNetDeltaK, MinCryoTempK, 420.0f);

                if (node.CoilTempK >= CoilQuenchTempK)
                {
                    node.Status = MagnetocaloricRegeneratorStatus.Quenched;
                    if (fluxBus != null)
                    {
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            8.5f,
                            9.0f,
                            microTickIndex,
                            CausalFluxKind.Thermal,
                            SourcePillarId));
                    }
                }
                else if (fluxBus != null && node.CoolingPowerKw > 0.2f && (microTickIndex % 8UL) == 0UL)
                {
                    float coolingFluxMag = Math.Clamp((node.CoolingPowerKw * 0.35f) + (node.IsSub40K ? 1.5f : 0.4f), 0.25f, 7.5f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        coolingFluxMag,
                        6.5f,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        SourcePillarId));
                }
            }

            // 6. Telemetry accumulation
            switch (node.Status)
            {
                case MagnetocaloricRegeneratorStatus.Magnetizing: magnetizingCount++; break;
                case MagnetocaloricRegeneratorStatus.Demagnetizing: demagnetizingCount++; break;
                case MagnetocaloricRegeneratorStatus.Regenerating: regeneratingCount++; break;
                case MagnetocaloricRegeneratorStatus.Quenched: quenchedCount++; break;
            }

            if (node.IsSub40K)
            {
                sub40KCount++;
            }

            coldSumK += node.ColdEndTempK;
            if (node.ColdEndTempK < minColdK) minColdK = node.ColdEndTempK;
            hotSumK += node.HotSinkTempK;
            coilSumK += node.CoilTempK;
            float absDs = MathF.Abs(node.EntropyDeltaJPerKgK);
            if (absDs > peakAbsDeltaS) peakAbsDeltaS = absDs;
            totalCoolingKw += node.CoolingPowerKw;
            totalLossesKw += node.HysteresisLossKw + node.EddyLossKw;
            fieldSumT += node.AppliedMagneticFieldT;
        }

        _latestSnapshot = new MagnetocaloricRegeneratorSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            MagnetizingCount = magnetizingCount,
            DemagnetizingCount = demagnetizingCount,
            RegeneratingCount = regeneratingCount,
            QuenchedCount = quenchedCount,
            Sub40KNodeCount = sub40KCount,
            MeanColdEndTempK = activeCount > 0 ? coldSumK / activeCount : AmbientCavernTempK,
            MinColdEndTempK = activeCount > 0 ? minColdK : AmbientCavernTempK,
            MeanHotSinkTempK = activeCount > 0 ? hotSumK / activeCount : AmbientCavernTempK,
            MeanCoilTempK = activeCount > 0 ? coilSumK / activeCount : NominalCoilTempK,
            PeakEntropyDeltaJPerKgK = peakAbsDeltaS,
            TotalCoolingPowerKw = totalCoolingKw,
            TotalLossesKw = totalLossesKw,
            MeanAppliedFieldT = activeCount > 0 ? fieldSumT / activeCount : 0.0f,
            CoupledVoxelsStepped = coupledVoxels,
            VoxelsFrozenCount = frozenVoxels,
            BrineCoupledCount = brineCoupledCount
        };

        PublishSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        MagnetocaloricRegeneratorSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.GlobalFieldScale = _globalFieldScale;
        next.DefaultCycleMode = _defaultCycleMode;
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindIndexById(ReadOnlySpan<MagnetocaloricRegeneratorNode> nodes, uint nodeId)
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
    private static float WrapAngleRad(float angle)
    {
        float twoPi = MathF.Tau;
        float wrapped = angle % twoPi;
        return wrapped < 0.0f ? wrapped + twoPi : wrapped;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryFindNearestBrineNode(
        ReadOnlySpan<CryogenicBrinePipeNode> brineNodes,
        Vector3 position,
        out CryogenicBrinePipeNode nearest)
    {
        float bestDistSq = BrineCouplingRangeMeters * BrineCouplingRangeMeters;
        bool found = false;
        nearest = default;

        for (int i = 0; i < brineNodes.Length; i++)
        {
            ref readonly CryogenicBrinePipeNode candidate = ref brineNodes[i];
            if (candidate.IsActive == 0 || candidate.IsBurst)
            {
                continue;
            }

            float distSq = Vector3.DistanceSquared(position, candidate.Position);
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                nearest = candidate;
                found = true;
            }
        }

        return found;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleAndCoupleVoxelNeighborhood(
        ref MagnetocaloricRegeneratorNode node,
        ref float phaseEnergyAccumulatorKj,
        ulong microTickIndex,
        IVoxelVolume? voxelVolume,
        UnifiedPotentialField? unifiedField,
        out float envTempK,
        out float envConductanceKwPerK,
        out int voxelsSampled,
        out int newlyFrozen)
    {
        newlyFrozen = 0;
        if (voxelVolume == null && unifiedField == null)
        {
            envTempK = AmbientCavernTempK;
            envConductanceKwPerK = 0.14f;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int count = 0;
        int waterCount = 0;
        int magmaCount = 0;
        int iceCount = 0;
        int solidCount = 0;
        float tempSumK = 0.0f;

        bool canCoolEnvironment = node.Status != MagnetocaloricRegeneratorStatus.Offline &&
                                  node.Status != MagnetocaloricRegeneratorStatus.Quenched &&
                                  node.ColdEndTempK < 270.0f;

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
                        if (mat == MaterialId.LiquidWater || (mat == MaterialId.None && uCell.WaterMassKg > 1.0f))
                        {
                            waterCount++;
                            if (canCoolEnvironment)
                            {
                                float deltaT = MathF.Max(0.0f, vTempK - node.ColdEndTempK);
                                float extractedKj = deltaT * 0.22f * FixedDeltaTime;
                                phaseEnergyAccumulatorKj += extractedKj;

                                if (extractedKj > 0.0f)
                                {
                                    unifiedField.AddThermalEnthalpy(vx, vy, vz, -extractedKj * 1000.0f);
                                }

                                bool hasLatest = unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState cooledCell);
                                float updatedTempK = hasLatest ? cooledCell.TemperatureKelvin : vTempK;

                                if (newlyFrozen < MaxPhaseTransitionsPerNodePerTick &&
                                    (updatedTempK <= 273.15f || phaseEnergyAccumulatorKj >= 1.15f))
                                {
                                    if (!hasLatest) cooledCell = uCell;
                                    float iceTempK = Math.Clamp(MathF.Min(271.0f, MathF.Max(180.0f, node.ColdEndTempK + 40.0f)), 180.0f, 272.0f);
                                    float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, cooledCell.WaterMassKg) * 4184.0f);
                                    cooledCell.MaterialIdRaw = (ushort)MaterialId.SolidIce;
                                    cooledCell.Flags = (ushort)((cooledCell.Flags | (ushort)UnifiedCellFlags.Solid | (ushort)UnifiedCellFlags.Active | (ushort)UnifiedCellFlags.InitializedFromVoxel) & ~(ushort)UnifiedCellFlags.Fluid);
                                    cooledCell.ThermalConductivityWmk = 2.22f;
                                    cooledCell.TemperatureKelvin = iceTempK;
                                    cooledCell.ThermalEnthalpyJ = (iceTempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
                                    if (unifiedField.SetCell(vx, vy, vz, in cooledCell))
                                    {
                                        newlyFrozen++;
                                        phaseEnergyAccumulatorKj = MathF.Max(0.0f, phaseEnergyAccumulatorKj - 1.15f);
                                    }
                                }
                            }
                        }
                        else if (mat == MaterialId.LiquidMagma)
                        {
                            magmaCount++;
                            if (canCoolEnvironment)
                            {
                                float deltaT = MathF.Max(0.0f, vTempK - node.ColdEndTempK);
                                float extractedJ = Math.Clamp(deltaT * 0.6f, 0.0f, 14000.0f);
                                if (extractedJ > 0.0f)
                                {
                                    unifiedField.AddThermalEnthalpy(vx, vy, vz, -extractedJ);
                                }

                                if (unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState cooledMagma) &&
                                    cooledMagma.TemperatureKelvin <= 1020.0f)
                                {
                                    cooledMagma.MaterialIdRaw = (ushort)MaterialId.RockObsidian;
                                    cooledMagma.Flags = (ushort)((cooledMagma.Flags | (ushort)UnifiedCellFlags.Solid | (ushort)UnifiedCellFlags.Active | (ushort)UnifiedCellFlags.InitializedFromVoxel) & ~(ushort)UnifiedCellFlags.Fluid);
                                    cooledMagma.ThermalConductivityWmk = 1.3f;
                                    unifiedField.SetCell(vx, vy, vz, in cooledMagma);
                                }
                            }
                        }
                        else if (mat == MaterialId.SolidIce || mat == MaterialId.SolidSnow)
                        {
                            iceCount++;
                        }
                        else if (uCell.IsSolid)
                        {
                            solidCount++;
                            if (canCoolEnvironment && MathF.Abs(vTempK - node.ColdEndTempK) > 0.5f)
                            {
                                float rockTransferJ = (node.ColdEndTempK - vTempK) * 16.0f * FixedDeltaTime;
                                unifiedField.AddThermalEnthalpy(vx, vy, vz, rockTransferJ);
                            }
                        }
                    }
                    else if (voxelVolume != null)
                    {
                        Voxel v = voxelVolume.GetVoxel(vx, vy, vz);
                        count++;
                        float vTempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                        tempSumK += vTempK;

                        if (v.Material == MaterialId.LiquidWater)
                        {
                            waterCount++;
                            if (canCoolEnvironment)
                            {
                                float deltaT = MathF.Max(0.0f, vTempK - node.ColdEndTempK);
                                phaseEnergyAccumulatorKj += deltaT * 0.22f * FixedDeltaTime;

                                if (vTempK > 273.15f && (microTickIndex % 6UL) == 0UL)
                                {
                                    ushort cooledK = (ushort)Math.Clamp((int)MathF.Floor(vTempK - MathF.Max(1.0f, deltaT * 0.08f)), 220, 373);
                                    if (cooledK < v.TemperatureK)
                                    {
                                        UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                                            voxelVolume, vx, vy, vz,
                                            new Voxel(v.Material, cooledK, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders),
                                            unifiedField);
                                    }
                                }

                                if (newlyFrozen < MaxPhaseTransitionsPerNodePerTick &&
                                    (vTempK <= 273.15f || phaseEnergyAccumulatorKj >= 1.15f))
                                {
                                    ushort iceTempK = (ushort)Math.Clamp((int)MathF.Round(MathF.Min(271.0f, MathF.Max(180.0f, node.ColdEndTempK + 40.0f))), 180, 272);
                                    if (UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                                        voxelVolume, vx, vy, vz,
                                        Voxel.CreateSolid(MaterialId.SolidIce, iceTempK),
                                        unifiedField))
                                    {
                                        newlyFrozen++;
                                        phaseEnergyAccumulatorKj = MathF.Max(0.0f, phaseEnergyAccumulatorKj - 1.15f);
                                    }
                                }
                            }
                        }
                        else if (v.Material == MaterialId.LiquidMagma)
                        {
                            magmaCount++;
                            if (canCoolEnvironment && (microTickIndex % 12UL) == 0UL)
                            {
                                ushort cooledMagmaK = (ushort)Math.Clamp(v.TemperatureK - 5, 950, 1800);
                                if (cooledMagmaK <= 1020)
                                {
                                    UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                                        voxelVolume, vx, vy, vz,
                                        Voxel.CreateSolid(MaterialId.RockObsidian, cooledMagmaK),
                                        unifiedField);
                                }
                                else if (cooledMagmaK < v.TemperatureK)
                                {
                                    UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                                        voxelVolume, vx, vy, vz,
                                        new Voxel(v.Material, cooledMagmaK, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders),
                                        unifiedField);
                                }
                            }
                        }
                        else if (v.Material == MaterialId.SolidIce || v.Material == MaterialId.SolidSnow)
                        {
                            iceCount++;
                        }
                        else if (v.IsSolid)
                        {
                            solidCount++;
                        }
                    }
                }
            }
        }

        voxelsSampled = count;
        envTempK = count > 0 ? tempSumK / count : AmbientCavernTempK;
        envConductanceKwPerK = 0.08f
            + (waterCount * 0.080f)
            + (magmaCount * 0.220f)
            + (iceCount * 0.040f)
            + (solidCount * 0.020f);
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
