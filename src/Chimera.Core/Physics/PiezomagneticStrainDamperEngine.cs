using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and magnetomechanical phase state of a <see cref="PiezomagneticDamperNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum PiezomagneticDamperStatus : byte
{
    Standby = 0,
    Damping = 1,
    EddyShunting = 2,
    Saturated = 3,
    Overheated = 4
}

/// <summary>
/// Unmanaged Terfenol-D piezomagnetic Villari strain damper node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="PiezomagneticStrainDamperEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PiezomagneticDamperNode
{
    public uint NodeId;
    public Vector3 Position;
    public float ShuntResistanceOhms;
    public float CoilInductanceHenries;
    public float BiasFieldAmpPerMeter;
    public float AppliedFieldAmpPerMeter;
    public float VillariCoeffTeslaPerPa;
    public float PermeabilityHenryPerM;
    public float MagneticFluxDensityTesla;
    public float FluxRateTeslaPerSec;
    public float InducedEmfVolts;
    public float ShuntCurrentAmps;
    public float ShuntDissipatedPowerW;
    public float EddyHysteresisPowerW;
    public float AxialStressPa;
    public float PillarDisplacementM;
    public float PillarVelocityMps;
    public float VibrationAttenuation01;
    public float CoreTempK;
    public float AmbientTempK;
    public float StructuralSpanRatio;
    public int CoupledVoxelsSampled;
    public PiezomagneticDamperStatus Status;
    public byte IsShuntClosed;
    public byte IsPillarGrounded;
    public byte IsActive;

    /// <summary>Terfenol-D core and copper shunt coil temperature in Celsius.</summary>
    public readonly float CoreTempC => SimulationConstants.KelvinToCelsius(CoreTempK);

    /// <summary>Normalized magnetic saturation ratio |B| / B_sat (values near 1.0 indicate Villari saturation).</summary>
    public readonly float SaturationRatio01 => Math.Clamp(
        MathF.Abs(MagneticFluxDensityTesla) / PiezomagneticStrainDamperEngine.TerfenolSaturationTesla,
        0.0f,
        1.5f);

    /// <summary>Normalized thermal headroom in [0, 1] before reaching overheat derating threshold.</summary>
    public readonly float ThermalMargin01 => Math.Clamp(
        (PiezomagneticStrainDamperEngine.OverheatTempK - CoreTempK) /
        (PiezomagneticStrainDamperEngine.OverheatTempK - PiezomagneticStrainDamperEngine.AmbientCavernTempK),
        0.0f,
        1.0f);
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="PiezomagneticStrainDamperEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PiezomagneticDamperSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int StandbyCount;
    public int DampingCount;
    public int EddyShuntingCount;
    public int SaturatedCount;
    public int OverheatedCount;
    public float MeanFluxDensityTesla;
    public float PeakFluxDensityTesla;
    public float PeakAxialStressPa;
    public float TotalShuntPowerW;
    public float TotalEddyHysteresisPowerW;
    public float MeanAttenuation01;
    public float MeanCoreTempK;
    public float MaxCoreTempK;
    public int CoupledVoxelsStepped;
    public int GroundedPillarCount;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class PiezomagneticDamperSnapshotBuffer
{
    public PiezomagneticDamperSnapshotFrame Summary;
    public readonly PiezomagneticDamperNode[] Nodes =
        new PiezomagneticDamperNode[PiezomagneticStrainDamperEngine.MaxNodes];
    public int NodeCount;
    public float GlobalStrainGain;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic piezomagnetic strain damper engine for cavern pillar stabilization.
/// Models Terfenol-D Villari magnetostrictive coupling (<c>B = d* · σ + μ^σ · H</c>),
/// sub-stepped RL shunt damping (<c>R_shunt, L_coil</c>), eddy-current and hysteresis core heating,
/// and cavern pillar vibration attenuation with bidirectional coupling to <see cref="IVoxelVolume"/>,
/// optional <see cref="DfStructuralIntegrityScanner"/> evaluation, <see cref="UnifiedPotentialField"/>,
/// and <see cref="CausalFluxBus"/> (<c>SeismicStrain</c> &amp; <c>Thermal</c> emit,
/// <c>SeismicStrain</c> &amp; <c>KineticShockwave</c> sample).
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class PiezomagneticStrainDamperEngine
{
    public const int MaxNodes = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    // SI Terfenol-D (Tb_0.3 Dy_0.7 Fe_1.92) & copper shunt coil constants
    public const float VacuumPermeabilityHPerM = 4.0e-7f * MathF.PI;
    public const float RelativePermeabilitySigma = 6.5f;
    public const float NominalPermeabilityHPerM = VacuumPermeabilityHPerM * RelativePermeabilitySigma;
    public const float NominalVillariCoeffTeslaPerPa = 1.15e-8f;
    public const float TerfenolSaturationTesla = 1.05f;
    public const float TerfenolYoungsModulusPa = 3.0e10f;
    public const float CoreLengthMeters = 0.45f;
    public const float CoreAreaSquareMeters = 0.012f;
    public const float CoilTurnCount = 420.0f;

    public const float DefaultShuntResistanceOhms = 2.4f;
    public const float MinShuntResistanceOhms = 0.05f;
    public const float MaxShuntResistanceOhms = 10000.0f;
    public const float OpenCircuitShuntOhms = 1.0e6f;

    public const float DefaultCoilInductanceHenries = 0.048f;
    public const float MinCoilInductanceHenries = 0.002f;
    public const float MaxCoilInductanceHenries = 5.0f;

    public const float DefaultBiasFieldAmpPerMeter = 28000.0f;
    public const float MinBiasFieldAmpPerMeter = 0.0f;
    public const float MaxBiasFieldAmpPerMeter = 160000.0f;

    public const float AmbientCavernTempK = 293.15f;
    public const float OverheatTempK = 453.15f;
    public const float OverheatRecoveryTempK = 408.15f;
    public const float CurieTempK = 653.15f;
    public const float MinCoreTempK = 4.2f;
    public const float MaxCoreTempK = 1200.0f;

    private const float PillarEffectiveLengthM = 2.5f;
    private const float PillarModalMassKg = 2400.0f;
    private const float PillarNaturalFreqRadPerSec = 50.26548f; // 8 Hz baseline cavern pillar mode
    private const float PillarSpringStiffnessNPerM = PillarModalMassKg * PillarNaturalFreqRadPerSec * PillarNaturalFreqRadPerSec;
    private const float PillarBaselineStructuralDamping = 0.04f * 2.0f * PillarModalMassKg * PillarNaturalFreqRadPerSec;
    private const float CoreThermalCapacityJPerK = 1850.0f;
    private const float EddyLossCoeffWPerTps2 = 0.45f;
    private const float HysteresisLossCoeffWPerT2ps = 3.2f;
    private const int SubStepsPerTick = 4;
    private const int SampleRadiusVoxels = 1;
    private const int StructuralScanStrideTicks = 12;
    private const byte SourcePillarId = 15;

    private readonly ContiguousBuffer<PiezomagneticDamperNode> _nodes;
    private readonly float[] _previousFluxDensityTesla;
    private readonly float[] _pendingStressImpulsePa;
    private readonly PiezomagneticDamperSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<PiezomagneticDamperSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private float _globalStrainGain;
    private uint _nextNodeId;
    private PiezomagneticDamperSnapshotFrame _latestSnapshot;
    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public PiezomagneticStrainDamperEngine()
    {
        _nodes = new ContiguousBuffer<PiezomagneticDamperNode>(MaxNodes);
        _previousFluxDensityTesla = new float[MaxNodes];
        _pendingStressImpulsePa = new float[MaxNodes];

        _globalStrainGain = 1.0f;
        _nextNodeId = 1u;

        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].GlobalStrainGain = _globalStrainGain;
        _snapshotBuffer = new DoubleBufferedSnapshot<PiezomagneticDamperSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodes.Count;
    public float GlobalStrainGain => _globalStrainGain;
    public PiezomagneticDamperSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<PiezomagneticDamperSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<PiezomagneticDamperNode> Nodes => _nodes.AsReadOnlySpan();
    public UnifiedPotentialField? UnifiedField => _unifiedField;

    /// <summary>
    /// Computes Terfenol-D Villari magnetostrictive magnetic flux density:
    /// <c>B = B_sat * tanh((d* · σ + μ^σ · H) / B_sat)</c> with smooth saturation at <see cref="TerfenolSaturationTesla"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeVillariFluxDensityTesla(
        float axialStressPa,
        float appliedFieldAmpPerMeter,
        float villariCoeffTeslaPerPa,
        float permeabilityHPerM,
        out bool isSaturated)
    {
        if (!float.IsFinite(axialStressPa) ||
            !float.IsFinite(appliedFieldAmpPerMeter) ||
            !float.IsFinite(villariCoeffTeslaPerPa) ||
            !float.IsFinite(permeabilityHPerM))
        {
            isSaturated = false;
            return 0.0f;
        }

        float linearB = (villariCoeffTeslaPerPa * axialStressPa) + (permeabilityHPerM * appliedFieldAmpPerMeter);
        float absRatio = MathF.Abs(linearB) / TerfenolSaturationTesla;
        isSaturated = absRatio >= 0.96f;

        float b = TerfenolSaturationTesla * MathF.Tanh(linearB / TerfenolSaturationTesla);
        return float.IsFinite(b) ? b : 0.0f;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for seismic/shockwave sampling and strain/thermal emission.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> so elastic stress attenuation,
    /// thermal enthalpy deposition, and voxel commits synchronize with Cluster 1 (zero raw SetVoxel bypasses).
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField)
    {
        _unifiedField = unifiedField;
    }

    /// <summary>
    /// Registers a piezomagnetic strain damper anchored to a cavern pillar at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxNodes"/> is reached.
    /// </summary>
    public uint RegisterDamper(
        Vector3 position,
        float shuntResistanceOhms = DefaultShuntResistanceOhms,
        float coilInductanceHenries = DefaultCoilInductanceHenries,
        float biasFieldAmpPerMeter = DefaultBiasFieldAmpPerMeter,
        float initialTempK = AmbientCavernTempK,
        bool isShuntClosed = true)
    {
        if (_nodes.Count >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        float safeR = float.IsFinite(shuntResistanceOhms)
            ? Math.Clamp(shuntResistanceOhms, MinShuntResistanceOhms, MaxShuntResistanceOhms)
            : DefaultShuntResistanceOhms;
        float safeL = float.IsFinite(coilInductanceHenries)
            ? Math.Clamp(coilInductanceHenries, MinCoilInductanceHenries, MaxCoilInductanceHenries)
            : DefaultCoilInductanceHenries;
        float safeH = float.IsFinite(biasFieldAmpPerMeter)
            ? Math.Clamp(biasFieldAmpPerMeter, MinBiasFieldAmpPerMeter, MaxBiasFieldAmpPerMeter)
            : DefaultBiasFieldAmpPerMeter;
        float safeT = float.IsFinite(initialTempK)
            ? Math.Clamp(initialTempK, MinCoreTempK, MaxCoreTempK)
            : AmbientCavernTempK;

        float initialB = ComputeVillariFluxDensityTesla(
            0.0f,
            safeH,
            NominalVillariCoeffTeslaPerPa,
            NominalPermeabilityHPerM,
            out bool saturated);

        int slot = _nodes.Count;
        uint id = _nextNodeId++;

        PiezomagneticDamperStatus initialStatus = safeT >= OverheatTempK
            ? PiezomagneticDamperStatus.Overheated
            : (saturated ? PiezomagneticDamperStatus.Saturated : PiezomagneticDamperStatus.Standby);

        var node = new PiezomagneticDamperNode
        {
            NodeId = id,
            Position = safePos,
            ShuntResistanceOhms = safeR,
            CoilInductanceHenries = safeL,
            BiasFieldAmpPerMeter = safeH,
            AppliedFieldAmpPerMeter = safeH,
            VillariCoeffTeslaPerPa = NominalVillariCoeffTeslaPerPa,
            PermeabilityHenryPerM = NominalPermeabilityHPerM,
            MagneticFluxDensityTesla = initialB,
            FluxRateTeslaPerSec = 0.0f,
            InducedEmfVolts = 0.0f,
            ShuntCurrentAmps = 0.0f,
            ShuntDissipatedPowerW = 0.0f,
            EddyHysteresisPowerW = 0.0f,
            AxialStressPa = 0.0f,
            PillarDisplacementM = 0.0f,
            PillarVelocityMps = 0.0f,
            VibrationAttenuation01 = isShuntClosed ? 0.35f : 0.05f,
            CoreTempK = safeT,
            AmbientTempK = AmbientCavernTempK,
            StructuralSpanRatio = 0.0f,
            CoupledVoxelsSampled = 0,
            Status = initialStatus,
            IsShuntClosed = isShuntClosed ? (byte)1 : (byte)0,
            IsPillarGrounded = 1,
            IsActive = 1
        };

        _nodes.Add(node);
        _previousFluxDensityTesla[slot] = initialB;
        _pendingStressImpulsePa[slot] = 0.0f;
        PublishSnapshotLocked();
        return id;
    }

    /// <summary>Updates the shunt damping resistor <c>R_shunt</c> in Ohms on damper <paramref name="nodeId"/>.</summary>
    public bool SetShuntResistance(uint nodeId, float resistanceOhms)
    {
        if (!float.IsFinite(resistanceOhms))
        {
            return false;
        }

        Span<PiezomagneticDamperNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].ShuntResistanceOhms = Math.Clamp(resistanceOhms, MinShuntResistanceOhms, MaxShuntResistanceOhms);
        return true;
    }

    /// <summary>Updates the pickup/shunt coil inductance <c>L_coil</c> in Henries on damper <paramref name="nodeId"/>.</summary>
    public bool SetCoilInductance(uint nodeId, float inductanceHenries)
    {
        if (!float.IsFinite(inductanceHenries))
        {
            return false;
        }

        Span<PiezomagneticDamperNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].CoilInductanceHenries = Math.Clamp(inductanceHenries, MinCoilInductanceHenries, MaxCoilInductanceHenries);
        return true;
    }

    /// <summary>Updates the permanent-magnet bias field <c>H_bias</c> in A/m on damper <paramref name="nodeId"/>.</summary>
    public bool SetBiasField(uint nodeId, float biasFieldAmpPerMeter)
    {
        if (!float.IsFinite(biasFieldAmpPerMeter))
        {
            return false;
        }

        Span<PiezomagneticDamperNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].BiasFieldAmpPerMeter = Math.Clamp(biasFieldAmpPerMeter, MinBiasFieldAmpPerMeter, MaxBiasFieldAmpPerMeter);
        return true;
    }

    /// <summary>Opens or closes the RL shunt circuit on damper <paramref name="nodeId"/>.</summary>
    public bool SetShuntClosed(uint nodeId, bool closed)
    {
        Span<PiezomagneticDamperNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        nodes[idx].IsShuntClosed = closed ? (byte)1 : (byte)0;
        return true;
    }

    /// <summary>Sets a global seismic strain gain multiplier across all active dampers.</summary>
    public void SetGlobalStrainGain(float gain)
    {
        if (!float.IsFinite(gain))
        {
            return;
        }

        _globalStrainGain = Math.Clamp(gain, 0.0f, 5.0f);
    }

    /// <summary>
    /// Injects a cavern pillar seismic/axial stress impulse in Pascals onto damper <paramref name="nodeId"/>.
    /// </summary>
    public bool ApplySeismicPulse(uint nodeId, float stressPa = 1.8e7f)
    {
        if (!float.IsFinite(stressPa))
        {
            return false;
        }

        Span<PiezomagneticDamperNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        float clampedStress = Math.Clamp(stressPa, -1.2e8f, 1.2e8f);
        _pendingStressImpulsePa[idx] = Math.Clamp(_pendingStressImpulsePa[idx] + clampedStress, -1.5e8f, 1.5e8f);
        return true;
    }

    /// <summary>Injects a seismic stress impulse across all active dampers. Returns count pulsed.</summary>
    public int ApplySeismicPulseAll(float stressPa = 1.8e7f)
    {
        if (!float.IsFinite(stressPa))
        {
            return 0;
        }

        Span<PiezomagneticDamperNode> nodes = _nodes.AsSpan();
        int count = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            if (ApplySeismicPulse(nodes[i].NodeId, stressPa))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Cools and resets damper <paramref name="nodeId"/> back to nominal standby operating conditions.
    /// </summary>
    public bool ResetNode(uint nodeId)
    {
        Span<PiezomagneticDamperNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        ref PiezomagneticDamperNode node = ref nodes[idx];
        node.CoreTempK = MathF.Min(AmbientCavernTempK + 4.0f, node.AmbientTempK > 100.0f ? node.AmbientTempK : AmbientCavernTempK);
        node.IsShuntClosed = 1;
        node.PillarDisplacementM = 0.0f;
        node.PillarVelocityMps = 0.0f;
        node.ShuntCurrentAmps = 0.0f;
        node.InducedEmfVolts = 0.0f;
        node.FluxRateTeslaPerSec = 0.0f;
        node.ShuntDissipatedPowerW = 0.0f;
        node.EddyHysteresisPowerW = 0.0f;
        node.AxialStressPa = 0.0f;
        node.AppliedFieldAmpPerMeter = node.BiasFieldAmpPerMeter;
        node.VillariCoeffTeslaPerPa = NominalVillariCoeffTeslaPerPa;
        node.PermeabilityHenryPerM = NominalPermeabilityHPerM;
        node.MagneticFluxDensityTesla = ComputeVillariFluxDensityTesla(
            0.0f,
            node.BiasFieldAmpPerMeter,
            NominalVillariCoeffTeslaPerPa,
            node.PermeabilityHenryPerM,
            out bool saturated);
        node.Status = saturated ? PiezomagneticDamperStatus.Saturated : PiezomagneticDamperStatus.Standby;
        _previousFluxDensityTesla[idx] = node.MagneticFluxDensityTesla;
        _pendingStressImpulsePa[idx] = 0.0f;
        return true;
    }

    /// <summary>Cools and resets all active dampers back to nominal standby state. Returns count reset.</summary>
    public int ResetAllNodes()
    {
        Span<PiezomagneticDamperNode> nodes = _nodes.AsSpan();
        int count = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            if (ResetNode(nodes[i].NodeId))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Looks up a piezomagnetic damper node by <paramref name="nodeId"/> without heap allocations.</summary>
    public bool TryGetNode(uint nodeId, out PiezomagneticDamperNode node)
    {
        ReadOnlySpan<PiezomagneticDamperNode> nodes = _nodes.AsReadOnlySpan();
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

    /// <summary>Copies active damper nodes into <paramref name="destination"/> for lock-free snapshots.</summary>
    public int CopyNodesTo(Span<PiezomagneticDamperNode> destination)
    {
        ReadOnlySpan<PiezomagneticDamperNode> nodes = _nodes.AsReadOnlySpan();
        int count = Math.Min(nodes.Length, destination.Length);
        nodes.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>Reads the latest published <see cref="PiezomagneticDamperSnapshotFrame"/> lock-free.</summary>
    public PiezomagneticDamperSnapshotFrame ReadSnapshot() => _snapshotBuffer.Current.Summary;

    /// <summary>Attempts to read the latest published <see cref="PiezomagneticDamperSnapshotFrame"/> lock-free.</summary>
    public bool TryGetSnapshot(out PiezomagneticDamperSnapshotFrame frame)
    {
        PiezomagneticDamperSnapshotBuffer current = _snapshotBuffer.Current;
        frame = current.Summary;
        return current.Initialized;
    }

    /// <summary>Clears all registered damper nodes and telemetry without freeing preallocated buffers.</summary>
    public void Reset()
    {
        _nodes.Clear();
        Array.Clear(_previousFluxDensityTesla, 0, _previousFluxDensityTesla.Length);
        Array.Clear(_pendingStressImpulsePa, 0, _pendingStressImpulsePa.Length);

        _globalStrainGain = 1.0f;
        _nextNodeId = 1u;
        _latestSnapshot = default;
        PublishSnapshotLocked();
    }

    /// <summary>
    /// Advances the piezomagnetic strain damper network by one deterministic 60 Hz tick,
    /// coupling with <paramref name="voxelVolume"/>, optional <see cref="DfStructuralIntegrityScanner"/> evaluation,
    /// <paramref name="unifiedField"/>, and <paramref name="fluxBus"/>, and publishing an atomic
    /// <see cref="DoubleBufferedSnapshot{T}"/>. Zero steady-state heap allocations.
    /// </summary>
    public PiezomagneticDamperSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        bool enableStructuralScan = true,
        UnifiedPotentialField? unifiedField = null,
        CausalFluxBus? fluxBus = null)
    {
        unifiedField ??= _unifiedField;
        fluxBus ??= _fluxBus;

        Span<PiezomagneticDamperNode> nodes = _nodes.AsSpan();
        int len = nodes.Length;

        int activeCount = 0;
        int standbyCount = 0;
        int dampingCount = 0;
        int eddyShuntingCount = 0;
        int saturatedCount = 0;
        int overheatedCount = 0;
        int coupledVoxelsTotal = 0;
        int groundedCount = 0;

        float fluxSumT = 0.0f;
        float peakFluxT = 0.0f;
        float peakStressPa = 0.0f;
        float totalShuntW = 0.0f;
        float totalEddyW = 0.0f;
        float attenuationSum = 0.0f;
        float tempSumK = 0.0f;
        float maxTempK = float.MinValue;

        const float SubDt = FixedDeltaTime / SubStepsPerTick;

        for (int i = 0; i < len; i++)
        {
            ref PiezomagneticDamperNode node = ref nodes[i];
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
                out float envConductanceWPerK,
                out float envElasticStressPa,
                out float envSeismicVel,
                out float ferrousOreBoost,
                out int voxelsSampled);

            node.AmbientTempK = envTempK;
            node.CoupledVoxelsSampled = voxelsSampled;
            coupledVoxelsTotal += voxelsSampled;

            // 2. Optional DfStructuralIntegrityScanner cavern pillar & roof span evaluation
            if (enableStructuralScan && voxelVolume != null)
            {
                int wx = (int)MathF.Floor(node.Position.X);
                int wy = (int)MathF.Floor(node.Position.Y);
                int wz = (int)MathF.Floor(node.Position.Z);

                bool grounded = DfStructuralIntegrityScanner.IsColumnGrounded(voxelVolume, wx, wy - 1, wz);
                node.IsPillarGrounded = grounded ? (byte)1 : (byte)0;

                if (microTickIndex == 0UL || ((microTickIndex + (ulong)i) % (ulong)StructuralScanStrideTicks) == 0UL)
                {
                    bool supported = DfStructuralIntegrityScanner.CheckStructuralIntegrity(
                        voxelVolume,
                        wx,
                        wy,
                        wz,
                        out int distToPillar,
                        out float maxAllowedSpan,
                        maxSearchRadius: 4);

                    if (!supported || distToPillar == int.MaxValue)
                    {
                        node.StructuralSpanRatio = 1.5f;
                    }
                    else if (maxAllowedSpan > 0.05f)
                    {
                        node.StructuralSpanRatio = Math.Clamp(distToPillar / maxAllowedSpan, 0.0f, 3.0f);
                    }
                    else
                    {
                        node.StructuralSpanRatio = 0.0f;
                    }
                }
            }
            else
            {
                node.IsPillarGrounded = 1;
            }

            if (node.IsPillarGrounded != 0)
            {
                groundedCount++;
            }

            // 3. Sample CausalFluxBus (SeismicStrain & KineticShockwave)
            float seismicFlux = 0.0f;
            float shockwaveFlux = 0.0f;
            if (fluxBus != null)
            {
                seismicFlux = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                shockwaveFlux = fluxBus.Sample(node.Position, CausalFluxKind.KineticShockwave, microTickIndex);
            }

            float safeSeismic = float.IsFinite(seismicFlux) ? Math.Clamp(seismicFlux, 0.0f, 50.0f) : 0.0f;
            float safeShock = float.IsFinite(shockwaveFlux) ? Math.Clamp(shockwaveFlux, 0.0f, 50.0f) : 0.0f;

            // Convert external seismic/shockwave & queued impulse into pillar axial stress & velocity kick
            float pendingImpulsePa = _pendingStressImpulsePa[i];
            _pendingStressImpulsePa[i] = 0.0f;

            float fluxStressPa = ((safeSeismic * 4.5e6f) + (safeShock * 6.5e6f)) * _globalStrainGain;
            float spanOverburdenStressPa = (node.StructuralSpanRatio * 1.8e6f) + (node.IsPillarGrounded == 0 ? 3.5e6f : 0.0f);
            float fieldStressPa = Math.Clamp(envElasticStressPa * 0.35f + MathF.Abs(envSeismicVel) * 1.2e6f, 0.0f, 6.0e7f);

            float externalExcitationPa = (pendingImpulsePa + fluxStressPa) * _globalStrainGain;
            if (MathF.Abs(externalExcitationPa) > 1.0f)
            {
                // Apply impulse momentum kick across the 1/60s window
                float impulseForceN = externalExcitationPa * CoreAreaSquareMeters;
                float dv = (impulseForceN / PillarModalMassKg) * FixedDeltaTime * 18.0f;
                node.PillarVelocityMps = Math.Clamp(node.PillarVelocityMps + dv, -12.0f, 12.0f);
            }

            // 4. Thermal derating of Villari coefficient d* (Curie / overheat hysteresis)
            bool wasOverheated = node.Status == PiezomagneticDamperStatus.Overheated;
            bool isOverheated = wasOverheated
                ? node.CoreTempK > OverheatRecoveryTempK
                : node.CoreTempK >= OverheatTempK;

            float thermalDerate = 1.0f;
            if (node.CoreTempK > 373.15f)
            {
                float ratio = Math.Clamp((node.CoreTempK - 373.15f) / (CurieTempK - 373.15f), 0.0f, 1.0f);
                thermalDerate = Math.Clamp(1.0f - (0.85f * ratio), 0.10f, 1.0f);
            }

            if (isOverheated)
            {
                thermalDerate *= 0.25f;
            }

            float effectiveDStar = NominalVillariCoeffTeslaPerPa * thermalDerate * ferrousOreBoost;
            node.VillariCoeffTeslaPerPa = effectiveDStar;
            node.PermeabilityHenryPerM = NominalPermeabilityHPerM * (isOverheated ? 0.45f : 1.0f);

            // 5. Sub-stepped Villari magnetomechanical + RL shunt ODE integration
            float effectiveR = node.IsShuntClosed != 0
                ? Math.Clamp(node.ShuntResistanceOhms, MinShuntResistanceOhms, MaxShuntResistanceOhms)
                : OpenCircuitShuntOhms;
            float effectiveL = Math.Clamp(node.CoilInductanceHenries, MinCoilInductanceHenries, MaxCoilInductanceHenries);

            float avgEmfV = 0.0f;
            float avgShuntPowerW = 0.0f;
            float avgEddyPowerW = 0.0f;
            float avgFluxRateTps = 0.0f;
            bool anySaturated = false;

            float currentA = float.IsFinite(node.ShuntCurrentAmps) ? node.ShuntCurrentAmps : 0.0f;
            float prevB = float.IsFinite(_previousFluxDensityTesla[i]) ? _previousFluxDensityTesla[i] : node.MagneticFluxDensityTesla;

            float gammaBase = (CoilTurnCount * CoreAreaSquareMeters * effectiveDStar * TerfenolYoungsModulusPa) / PillarEffectiveLengthM;
            float impedanceSq = (effectiveR * effectiveR) + MathF.Pow(PillarNaturalFreqRadPerSec * effectiveL, 2.0f);
            float baseEmDamper = (node.IsShuntClosed != 0 && impedanceSq > 1.0e-6f)
                ? (gammaBase * gammaBase * effectiveR) / impedanceSq
                : 0.0f;

            for (int sub = 0; sub < SubStepsPerTick; sub++)
            {
                // Strain & axial stress on core
                float dynamicStrain = node.PillarDisplacementM / PillarEffectiveLengthM;
                float dynamicStressPa = TerfenolYoungsModulusPa * dynamicStrain * 0.08f;
                float totalStressPa = Math.Clamp(
                    spanOverburdenStressPa + fieldStressPa + dynamicStressPa + (externalExcitationPa * 0.25f),
                    -2.5e8f,
                    2.5e8f);

                // Coil demagnetizing / reaction field H = H_bias - (N * I / L_core)
                float coilReactionH = (CoilTurnCount * currentA) / CoreLengthMeters;
                float appliedH = Math.Clamp(node.BiasFieldAmpPerMeter - coilReactionH, -MaxBiasFieldAmpPerMeter, MaxBiasFieldAmpPerMeter);

                float fluxB = ComputeVillariFluxDensityTesla(
                    totalStressPa,
                    appliedH,
                    effectiveDStar,
                    node.PermeabilityHenryPerM,
                    out bool subSat);

                if (subSat)
                {
                    anySaturated = true;
                }

                float dBdt = (fluxB - prevB) / SubDt;
                prevB = fluxB;

                // Faraday induced EMF: E = -N * A * dB/dt
                float emfV = -CoilTurnCount * CoreAreaSquareMeters * dBdt;

                // Unconditionally stable backward Euler RL shunt update:
                // L * (I_next - I) / dt + R * I_next = E
                float nextCurrentA = ((effectiveL * currentA) + (emfV * SubDt)) / (effectiveL + (effectiveR * SubDt));
                currentA = Math.Clamp(nextCurrentA, -500.0f, 500.0f);

                // Saturation reduces incremental dB/d(sigma) responsiveness
                float satMargin01 = Math.Clamp(1.0f - MathF.Pow(MathF.Abs(fluxB) / TerfenolSaturationTesla, 2.0f), 0.05f, 1.0f);
                float emDamper = baseEmDamper * satMargin01;
                float eddyMechDamper = 2200.0f * thermalDerate;

                float springForceN = -PillarSpringStiffnessNPerM * node.PillarDisplacementM;
                float dampingForceN = -(PillarBaselineStructuralDamping + emDamper + eddyMechDamper) * node.PillarVelocityMps;
                float lenzBackForceN = node.IsShuntClosed != 0
                    ? Math.Clamp(-MathF.CopySign(MathF.Abs(currentA) * 18.0f * satMargin01, node.PillarVelocityMps), -1.2e5f, 1.2e5f)
                    : 0.0f;

                float netForceN = springForceN + dampingForceN + lenzBackForceN;
                node.PillarVelocityMps = Math.Clamp(
                    node.PillarVelocityMps + ((netForceN / PillarModalMassKg) * SubDt),
                    -15.0f,
                    15.0f);
                node.PillarDisplacementM = Math.Clamp(
                    node.PillarDisplacementM + (node.PillarVelocityMps * SubDt),
                    -0.12f,
                    0.12f);

                float subShuntPowerW = node.IsShuntClosed != 0 ? (currentA * currentA * effectiveR) : 0.0f;
                float absDbDt = MathF.Abs(dBdt);
                float subEddyPowerW = (EddyLossCoeffWPerTps2 * dBdt * dBdt) +
                                      (HysteresisLossCoeffWPerT2ps * MathF.Abs(fluxB) * absDbDt);

                node.AxialStressPa = totalStressPa;
                node.AppliedFieldAmpPerMeter = appliedH;
                node.MagneticFluxDensityTesla = fluxB;

                avgEmfV += emfV * (1.0f / SubStepsPerTick);
                avgFluxRateTps += dBdt * (1.0f / SubStepsPerTick);
                avgShuntPowerW += subShuntPowerW * (1.0f / SubStepsPerTick);
                avgEddyPowerW += subEddyPowerW * (1.0f / SubStepsPerTick);
            }

            _previousFluxDensityTesla[i] = prevB;
            node.FluxRateTeslaPerSec = avgFluxRateTps;
            node.InducedEmfVolts = avgEmfV;
            node.ShuntCurrentAmps = currentA;
            node.ShuntDissipatedPowerW = avgShuntPowerW;
            node.EddyHysteresisPowerW = avgEddyPowerW;

            // Compute cavern pillar vibration attenuation efficiency [0, 1]
            float satEfficiency = Math.Clamp(1.0f - (0.75f * MathF.Pow(MathF.Abs(node.MagneticFluxDensityTesla) / TerfenolSaturationTesla, 2.0f)), 0.08f, 1.0f);
            float effectiveTotalDamper = PillarBaselineStructuralDamping + (baseEmDamper * satEfficiency) + (2200.0f * thermalDerate);
            float zetaTotal = effectiveTotalDamper / (2.0f * PillarModalMassKg * PillarNaturalFreqRadPerSec);
            float zetaBase = PillarBaselineStructuralDamping / (2.0f * PillarModalMassKg * PillarNaturalFreqRadPerSec);
            float rawAtten = zetaTotal > 1.0e-5f
                ? Math.Clamp((zetaTotal - zetaBase) / (zetaTotal + 0.15f), 0.0f, 0.96f)
                : 0.0f;
            node.VibrationAttenuation01 = isOverheated ? rawAtten * 0.30f : rawAtten;

            // 6. Eddy hysteresis + shunt Joule heating & UnifiedPotentialField enthalpy coupling
            float coolingW = envConductanceWPerK * (node.CoreTempK - envTempK);
            float netHeatW = avgShuntPowerW + avgEddyPowerW - coolingW;
            float deltaTempK = (netHeatW / CoreThermalCapacityJPerK) * FixedDeltaTime;
            node.CoreTempK = Math.Clamp(node.CoreTempK + deltaTempK, MinCoreTempK, MaxCoreTempK);

            if (unifiedField != null)
            {
                CoupleToUnifiedPotentialField(in node, unifiedField, avgShuntPowerW + avgEddyPowerW);
            }

            // 7. Determine operational status
            bool postOverheated = wasOverheated
                ? node.CoreTempK > OverheatRecoveryTempK
                : node.CoreTempK >= OverheatTempK;

            if (postOverheated)
            {
                node.Status = PiezomagneticDamperStatus.Overheated;
            }
            else if (anySaturated)
            {
                node.Status = PiezomagneticDamperStatus.Saturated;
            }
            else if (node.IsShuntClosed != 0 && (avgShuntPowerW >= 4.0f || MathF.Abs(currentA) >= 0.65f))
            {
                node.Status = PiezomagneticDamperStatus.EddyShunting;
            }
            else if (MathF.Abs(node.PillarVelocityMps) >= 0.0025f || MathF.Abs(avgFluxRateTps) >= 0.04f || safeSeismic >= 0.05f || safeShock >= 0.05f)
            {
                node.Status = PiezomagneticDamperStatus.Damping;
            }
            else
            {
                node.Status = PiezomagneticDamperStatus.Standby;
            }

            // 8. CausalFluxBus emissions (Thermal & SeismicStrain)
            if (fluxBus != null)
            {
                float totalPowerW = avgShuntPowerW + avgEddyPowerW;
                if ((totalPowerW >= 15.0f || node.Status == PiezomagneticDamperStatus.Overheated) &&
                    (microTickIndex % 10UL) == 0UL)
                {
                    float thermalMag = Math.Clamp((totalPowerW * 0.008f) + MathF.Max(0.0f, node.CoreTempK - AmbientCavernTempK) * 0.025f, 0.25f, 12.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        thermalMag,
                        8.0f,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        SourcePillarId));
                }

                if ((node.Status == PiezomagneticDamperStatus.Saturated || MathF.Abs(node.PillarVelocityMps) >= 0.08f) &&
                    (microTickIndex % 10UL) == 0UL)
                {
                    float strainResidualFactor = node.Status == PiezomagneticDamperStatus.Saturated
                        ? 1.0f
                        : Math.Clamp(1.0f - node.VibrationAttenuation01, 0.10f, 1.0f);
                    float strainMag = Math.Clamp(MathF.Abs(node.PillarVelocityMps) * 2.2f * strainResidualFactor, 0.20f, 10.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        strainMag,
                        9.0f,
                        microTickIndex,
                        CausalFluxKind.SeismicStrain,
                        SourcePillarId));
                }
            }

            // 9. Accumulate snapshot telemetry
            switch (node.Status)
            {
                case PiezomagneticDamperStatus.Damping: dampingCount++; break;
                case PiezomagneticDamperStatus.EddyShunting: eddyShuntingCount++; break;
                case PiezomagneticDamperStatus.Saturated: saturatedCount++; break;
                case PiezomagneticDamperStatus.Overheated: overheatedCount++; break;
                default: standbyCount++; break;
            }

            float absB = MathF.Abs(node.MagneticFluxDensityTesla);
            fluxSumT += absB;
            if (absB > peakFluxT) peakFluxT = absB;

            float absStress = MathF.Abs(node.AxialStressPa);
            if (absStress > peakStressPa) peakStressPa = absStress;

            totalShuntW += node.ShuntDissipatedPowerW;
            totalEddyW += node.EddyHysteresisPowerW;
            attenuationSum += node.VibrationAttenuation01;
            tempSumK += node.CoreTempK;
            if (node.CoreTempK > maxTempK) maxTempK = node.CoreTempK;
        }

        _latestSnapshot = new PiezomagneticDamperSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            StandbyCount = standbyCount,
            DampingCount = dampingCount,
            EddyShuntingCount = eddyShuntingCount,
            SaturatedCount = saturatedCount,
            OverheatedCount = overheatedCount,
            MeanFluxDensityTesla = activeCount > 0 ? fluxSumT / activeCount : 0.0f,
            PeakFluxDensityTesla = peakFluxT,
            PeakAxialStressPa = peakStressPa,
            TotalShuntPowerW = totalShuntW,
            TotalEddyHysteresisPowerW = totalEddyW,
            MeanAttenuation01 = activeCount > 0 ? attenuationSum / activeCount : 0.0f,
            MeanCoreTempK = activeCount > 0 ? tempSumK / activeCount : AmbientCavernTempK,
            MaxCoreTempK = activeCount > 0 ? maxTempK : AmbientCavernTempK,
            CoupledVoxelsStepped = coupledVoxelsTotal,
            GroundedPillarCount = groundedCount
        };

        PublishSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        PiezomagneticDamperSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.GlobalStrainGain = _globalStrainGain;
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindIndexById(ReadOnlySpan<PiezomagneticDamperNode> nodes, uint nodeId)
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
    private static void CoupleToUnifiedPotentialField(
        in PiezomagneticDamperNode node,
        UnifiedPotentialField unifiedField,
        float dissipatedPowerW)
    {
        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        // Deposit dissipated shunt + eddy heat enthalpy at damper anchor cell
        float heatJ = MathF.Max(0.0f, dissipatedPowerW) * FixedDeltaTime;
        if (heatJ > 0.001f)
        {
            unifiedField.AddThermalEnthalpy(cx, cy, cz, heatJ);
        }

        // Attenuate dynamic seismic wave velocity & excess elastic stress in pillar neighborhood
        if (node.VibrationAttenuation01 <= 0.05f)
        {
            return;
        }

        float dampFactor = Math.Clamp(1.0f - (node.VibrationAttenuation01 * 0.25f * FixedDeltaTime * 12.0f), 0.65f, 1.0f);
        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    int vx = cx + dx;
                    int vy = cy + dy;
                    int vz = cz + dz;
                    if (!unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState cell))
                    {
                        continue;
                    }

                    bool dirty = false;
                    if (MathF.Abs(cell.SeismicWaveVelocity) > 0.001f)
                    {
                        cell.SeismicWaveVelocity *= dampFactor;
                        dirty = true;
                    }

                    if (cell.ElasticStressPa > 1000.0f)
                    {
                        cell.ElasticStressPa *= dampFactor;
                        dirty = true;
                    }

                    if (dirty)
                    {
                        unifiedField.SetCell(vx, vy, vz, in cell);
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleVoxelAndUnifiedEnvironment(
        in PiezomagneticDamperNode node,
        IVoxelVolume? voxelVolume,
        UnifiedPotentialField? unifiedField,
        out float envTempK,
        out float envConductanceWPerK,
        out float envElasticStressPa,
        out float envSeismicVel,
        out float ferrousOreBoost,
        out int voxelsSampled)
    {
        if (voxelVolume == null && unifiedField == null)
        {
            envTempK = AmbientCavernTempK;
            envConductanceWPerK = 14.5f;
            envElasticStressPa = 0.0f;
            envSeismicVel = 0.0f;
            ferrousOreBoost = 1.0f;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int count = 0;
        int solidCount = 0;
        int ferrousCount = 0;
        int waterCount = 0;
        int magmaCount = 0;
        float tempSumK = 0.0f;
        float maxStressPa = 0.0f;
        float maxSeismicVel = 0.0f;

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

                        if (uCell.ElasticStressPa > maxStressPa) maxStressPa = uCell.ElasticStressPa;
                        float absVel = MathF.Abs(uCell.SeismicWaveVelocity);
                        if (absVel > maxSeismicVel) maxSeismicVel = absVel;

                        if ((uCell.Flags & (ushort)UnifiedCellFlags.Solid) != 0) solidCount++;

                        MaterialId mat = (MaterialId)uCell.MaterialIdRaw;
                        if (mat == MaterialId.LiquidMagma) magmaCount++;
                        else if (mat == MaterialId.LiquidWater) waterCount++;
                        else if (mat == MaterialId.OreMagnetite || mat == MaterialId.MetalIron || mat == MaterialId.MetalSteel || mat == MaterialId.RockBasalt) ferrousCount++;
                    }
                    else if (voxelVolume != null)
                    {
                        Voxel v = voxelVolume.GetVoxel(vx, vy, vz);
                        count++;

                        float vTempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                        tempSumK += vTempK;

                        if (v.IsSolid) solidCount++;
                        if (v.Material == MaterialId.LiquidMagma) magmaCount++;
                        else if (v.Material == MaterialId.LiquidWater) waterCount++;
                        else if (v.Material == MaterialId.OreMagnetite || v.Material == MaterialId.MetalIron || v.Material == MaterialId.MetalSteel || v.Material == MaterialId.RockBasalt) ferrousCount++;
                    }
                }
            }
        }

        voxelsSampled = count;
        envTempK = count > 0 ? tempSumK / count : AmbientCavernTempK;
        envConductanceWPerK = 12.0f + (solidCount * 0.65f) + (waterCount * 2.4f) + (magmaCount * 0.4f);
        envElasticStressPa = maxStressPa;
        envSeismicVel = maxSeismicVel;
        ferrousOreBoost = Math.Clamp(1.0f + (ferrousCount * 0.04f), 1.0f, 1.32f);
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
