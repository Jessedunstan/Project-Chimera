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
/// Operational and failure state of a <see cref="FrostLineBrineConduitNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum FrostLineBrineConduitStatus : byte
{
    Nominal = 0,
    Frosting = 1,
    SlushWarning = 2,
    BurstFrozen = 3,
    BurstOverpressure = 4,
    Purged = 5
}

/// <summary>
/// Unmanaged frost-line brine conduit loop node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="FrostLineBrineConduitEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FrostLineBrineConduitNode
{
    public uint NodeId;
    public uint NextNodeId;
    public Vector3 Position;
    public float BrineTempK;
    public float SalinityMassFraction;
    public float EutecticFreezeTempK;
    public float PressureKpa;
    public float PressureDropKpa;
    public float MassFlowKgPerSec;
    public float EnthalpyFluxKw;
    public float VentedEnthalpyKj;
    public float FrostThicknessMm;
    public float ReynoldsNumber;
    public float PipeRadiusM;
    public FrostLineBrineConduitStatus Status;
    public byte IsChillerNode;
    public byte IsActive;
    private byte _reserved;

    /// <summary>Brine temperature converted to Celsius.</summary>
    public readonly float BrineTempC => SimulationConstants.KelvinToCelsius(BrineTempK);

    /// <summary>True when the pipe node has ruptured due to freeze expansion or overpressure.</summary>
    public readonly bool IsBurst =>
        Status == FrostLineBrineConduitStatus.BurstFrozen ||
        Status == FrostLineBrineConduitStatus.BurstOverpressure;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="FrostLineBrineConduitEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FrostLineBrineConduitSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int ChillerNodeCount;
    public int BurstNodeCount;
    public float MeanBrineTempK;
    public float MinBrineTempK;
    public float MaxPressureKpa;
    public float TotalEnthalpyFluxKw;
    public float TotalMassFlowKgPerSec;
    public float TotalVentedEnthalpyKj;
    public float MeanFrostThicknessMm;
    public int CoupledVoxelsStepped;
    public int VoxelsFrozenCount;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class FrostLineBrineConduitSnapshotBuffer
{
    public FrostLineBrineConduitSnapshotFrame Summary;
    public readonly FrostLineBrineConduitNode[] Nodes = new FrostLineBrineConduitNode[FrostLineBrineConduitEngine.MaxNodes];
    public int NodeCount;
    public float ChillerTargetTempK;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic frost-line brine cooling conduit loop engine.
/// Models sub-zero brine chill transport, salinity-dependent freezing point depression,
/// laminar/turbulent friction pressure drop, conduit freeze-burst &amp; overpressure
/// rupture with chill venting, and <see cref="IVoxelVolume"/> thermal/phase coupling
/// (freezing water into ice, absorbing heat from magma/rock, and accumulating exterior frost).
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class FrostLineBrineConduitEngine
{
    public const int MaxNodes = 64;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const float DefaultChillerTargetTempK = 258.15f; // -15.0 C
    public const float MinChillerTargetTempK = 215.0f;
    public const float MaxChillerTargetTempK = 285.0f;
    public const float DefaultSalinityMassFraction = 0.233f; // NaCl eutectic ~252.0 K (-21.15 C)
    public const float MaxSalinityMassFraction = 0.30f;
    public const float DefaultPipeRadiusM = 0.12f;
    public const float AtmosphericPressureKpa = 101.325f;
    public const float PumpHeaderPressureKpa = 680.0f;
    public const float BurstPressureKpa = 2400.0f;
    public const float MaxFrostThicknessMm = 45.0f;

    private const float AmbientCavernTempK = 293.15f;
    private const float BrineSpecificHeatKjKgK = 3.28f;
    private const float SegmentFluidMassKg = 14.0f;
    private const float DefaultSegmentLengthM = 2.5f;
    private const float GravityMps2 = 9.81f;
    private const int SampleRadiusVoxels = 1;
    private const int MaxPhaseTransitionsPerNodePerTick = 2;

    private readonly ContiguousBuffer<FrostLineBrineConduitNode> _nodes;
    private readonly float[] _scratchAdvectedTempK;
    private readonly float[] _scratchAdvectedPressureKpa;
    private readonly float[] _scratchAdvectedFlowKgPerSec;
    private readonly float[] _phaseEnergyAccumulatorKj;

    private readonly FrostLineBrineConduitSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<FrostLineBrineConduitSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private float _chillerTargetTempK;
    private uint _nextNodeId;
    private FrostLineBrineConduitSnapshotFrame _latestSnapshot;
    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public FrostLineBrineConduitEngine()
    {
        _nodes = new ContiguousBuffer<FrostLineBrineConduitNode>(MaxNodes);
        _scratchAdvectedTempK = new float[MaxNodes];
        _scratchAdvectedPressureKpa = new float[MaxNodes];
        _scratchAdvectedFlowKgPerSec = new float[MaxNodes];
        _phaseEnergyAccumulatorKj = new float[MaxNodes];

        _chillerTargetTempK = DefaultChillerTargetTempK;
        _nextNodeId = 1u;

        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].ChillerTargetTempK = _chillerTargetTempK;
        _snapshotBuffer = new DoubleBufferedSnapshot<FrostLineBrineConduitSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodes.Count;
    public float ChillerTargetTempK => _chillerTargetTempK;
    public FrostLineBrineConduitSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<FrostLineBrineConduitSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<FrostLineBrineConduitNode> Nodes => _nodes.AsReadOnlySpan();
    public UnifiedPotentialField? UnifiedField => _unifiedField;

    /// <summary>
    /// Computes the salinity-dependent freezing point depression in Kelvin.
    /// Pure water (0.0) freezes at 273.15 K; NaCl eutectic (0.233) reaches 252.0 K (-21.15 C);
    /// CaCl2-fortified brine (up to 0.30) reaches 222.0 K (-51.15 C).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeEutecticFreezeTempK(float salinityMassFraction)
    {
        float s = float.IsFinite(salinityMassFraction)
            ? Math.Clamp(salinityMassFraction, 0.0f, MaxSalinityMassFraction)
            : DefaultSalinityMassFraction;

        if (s <= DefaultSalinityMassFraction)
        {
            float t = s / DefaultSalinityMassFraction;
            return 273.15f - 21.15f * ((0.85f * t) + (0.15f * t * t));
        }

        float tHigh = (s - DefaultSalinityMassFraction) / (MaxSalinityMassFraction - DefaultSalinityMassFraction);
        return 252.0f - (30.0f * tHigh);
    }

    /// <summary>
    /// Registers a cryogenic brine pipe node at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxNodes"/> is reached.
    /// </summary>
    public uint RegisterPipeNode(
        Vector3 position,
        uint nextNodeId = 0u,
        bool isChillerNode = false,
        float initialTempK = 263.15f,
        float salinityMassFraction = DefaultSalinityMassFraction,
        float pipeRadiusM = DefaultPipeRadiusM)
    {
        if (_nodes.Count >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        float safeSalinity = float.IsFinite(salinityMassFraction)
            ? Math.Clamp(salinityMassFraction, 0.0f, MaxSalinityMassFraction)
            : DefaultSalinityMassFraction;

        float safeTempK = float.IsFinite(initialTempK)
            ? Math.Clamp(initialTempK, 190.0f, 1200.0f)
            : 263.15f;

        float safeRadius = float.IsFinite(pipeRadiusM)
            ? Math.Clamp(pipeRadiusM, 0.04f, 0.45f)
            : DefaultPipeRadiusM;

        uint id = _nextNodeId++;
        int slot = _nodes.Count;
        _phaseEnergyAccumulatorKj[slot] = 0.0f;

        _nodes.Add(new FrostLineBrineConduitNode
        {
            NodeId = id,
            NextNodeId = nextNodeId,
            Position = safePos,
            BrineTempK = safeTempK,
            SalinityMassFraction = safeSalinity,
            EutecticFreezeTempK = ComputeEutecticFreezeTempK(safeSalinity),
            PressureKpa = isChillerNode ? PumpHeaderPressureKpa : 420.0f,
            PressureDropKpa = 0.0f,
            MassFlowKgPerSec = isChillerNode ? 2.6f : 2.4f,
            EnthalpyFluxKw = 0.0f,
            VentedEnthalpyKj = 0.0f,
            FrostThicknessMm = 0.0f,
            ReynoldsNumber = 0.0f,
            PipeRadiusM = safeRadius,
            Status = FrostLineBrineConduitStatus.Nominal,
            IsChillerNode = isChillerNode ? (byte)1 : (byte)0,
            IsActive = 1
        });

        return id;
    }

    /// <summary>
    /// Links <paramref name="fromNodeId"/> downstream to <paramref name="toNodeId"/> without heap allocations.
    /// </summary>
    public bool LinkPipeNodes(uint fromNodeId, uint toNodeId)
    {
        if (fromNodeId == 0u || fromNodeId == toNodeId)
        {
            return false;
        }

        Span<FrostLineBrineConduitNode> nodes = _nodes.AsSpan();
        int fromIdx = FindIndexById(nodes, fromNodeId);
        if (fromIdx < 0)
        {
            return false;
        }

        if (toNodeId != 0u && FindIndexById(nodes, toNodeId) < 0)
        {
            return false;
        }

        nodes[fromIdx].NextNodeId = toNodeId;
        return true;
    }

    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> so thermal enthalpy extraction
    /// and phase-change commits route through Cluster 1 instead of uncoupled <see cref="IVoxelVolume.SetVoxel"/> bypasses.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField)
    {
        _unifiedField = unifiedField;
    }

    /// <summary>
    /// Sets the cryogenic chiller evaporator target temperature in Kelvin.
    /// </summary>
    public void SetChillerTargetTempK(float targetTempK)
    {
        if (!float.IsFinite(targetTempK))
        {
            return;
        }

        _chillerTargetTempK = Math.Clamp(targetTempK, MinChillerTargetTempK, MaxChillerTargetTempK);
    }

    /// <summary>
    /// Purges ice plugs and repairs a ruptured or slush-choked node, restoring nominal loop circulation.
    /// </summary>
    public bool PurgeAndRepairNode(uint nodeId)
    {
        Span<FrostLineBrineConduitNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0)
        {
            return false;
        }

        ref FrostLineBrineConduitNode node = ref nodes[idx];
        node.Status = FrostLineBrineConduitStatus.Purged;
        node.FrostThicknessMm = 0.0f;
        node.PressureKpa = node.IsChillerNode != 0 ? PumpHeaderPressureKpa : 420.0f;
        node.BrineTempK = MathF.Max(node.BrineTempK, node.EutecticFreezeTempK + 4.0f);
        node.MassFlowKgPerSec = node.IsChillerNode != 0 ? 2.6f : 2.2f;
        _phaseEnergyAccumulatorKj[idx] = 0.0f;
        return true;
    }

    /// <summary>
    /// Purges and repairs all burst or slush-warned nodes in the network. Returns count repaired.
    /// </summary>
    public int PurgeAllBurstNodes()
    {
        Span<FrostLineBrineConduitNode> nodes = _nodes.AsSpan();
        int repaired = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                continue;
            }

            if (nodes[i].IsBurst || nodes[i].Status == FrostLineBrineConduitStatus.SlushWarning || nodes[i].FrostThicknessMm > 1.0f)
            {
                PurgeAndRepairNode(nodes[i].NodeId);
                repaired++;
            }
        }

        return repaired;
    }

    /// <summary>
    /// Looks up a pipe node by <paramref name="nodeId"/> without heap allocations.
    /// </summary>
    public bool TryGetNode(uint nodeId, out FrostLineBrineConduitNode node)
    {
        ReadOnlySpan<FrostLineBrineConduitNode> nodes = _nodes.AsReadOnlySpan();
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
    /// Copies active pipe nodes into <paramref name="destination"/> for lock-free snapshot publishing.
    /// </summary>
    public int CopyNodesTo(Span<FrostLineBrineConduitNode> destination)
    {
        ReadOnlySpan<FrostLineBrineConduitNode> nodes = _nodes.AsReadOnlySpan();
        int count = Math.Min(nodes.Length, destination.Length);
        nodes.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Reads the latest published <see cref="FrostLineBrineConduitSnapshotFrame"/> lock-free via <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public FrostLineBrineConduitSnapshotFrame ReadSnapshot() => _snapshotBuffer.Current.Summary;

    /// <summary>
    /// Attempts to read the latest published <see cref="FrostLineBrineConduitSnapshotFrame"/> lock-free.
    /// </summary>
    public bool TryGetSnapshot(out FrostLineBrineConduitSnapshotFrame frame)
    {
        FrostLineBrineConduitSnapshotBuffer current = _snapshotBuffer.Current;
        frame = current.Summary;
        return current.Initialized;
    }

    /// <summary>
    /// Clears all registered nodes and telemetry without freeing preallocated buffers.
    /// </summary>
    public void Reset()
    {
        _nodes.Clear();
        Array.Clear(_scratchAdvectedTempK, 0, _scratchAdvectedTempK.Length);
        Array.Clear(_scratchAdvectedPressureKpa, 0, _scratchAdvectedPressureKpa.Length);
        Array.Clear(_scratchAdvectedFlowKgPerSec, 0, _scratchAdvectedFlowKgPerSec.Length);
        Array.Clear(_phaseEnergyAccumulatorKj, 0, _phaseEnergyAccumulatorKj.Length);

        _nextNodeId = 1u;
        _latestSnapshot = default;
        PublishSnapshotLocked();
    }

    /// <summary>
    /// Advances the cryogenic brine pipe network by one deterministic 60 Hz tick, coupling with
    /// <paramref name="voxelVolume"/> and/or <paramref name="unifiedField"/>, optionally exchanging thermal/shockwave quanta via
    /// <paramref name="fluxBus"/>, and publishing an atomic <see cref="DoubleBufferedSnapshot{T}"/>.
    /// Zero steady-state heap allocations.
    /// </summary>
    public FrostLineBrineConduitSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        CausalFluxBus? fluxBus = null,
        UnifiedPotentialField? unifiedField = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;
        Span<FrostLineBrineConduitNode> nodes = _nodes.AsSpan();
        int len = nodes.Length;

        int activeCount = 0;
        int chillerCount = 0;
        int burstCount = 0;
        int coupledVoxels = 0;
        int frozenVoxels = 0;
        float tempSumK = 0.0f;
        float minTempK = float.MaxValue;
        float maxPressureKpa = 0.0f;
        float totalEnthalpyFluxKw = 0.0f;
        float totalMassFlow = 0.0f;
        float totalVentedKj = 0.0f;
        float totalFrostMm = 0.0f;

        // Pass 1: Local thermofluids, Darcy-Weisbach drop, UnifiedPotentialField / IVoxelVolume coupling & freeze-burst checks
        for (int i = 0; i < len; i++)
        {
            ref FrostLineBrineConduitNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                _scratchAdvectedTempK[i] = node.BrineTempK;
                _scratchAdvectedPressureKpa[i] = node.PressureKpa;
                _scratchAdvectedFlowKgPerSec[i] = 0.0f;
                continue;
            }

            activeCount++;
            if (node.IsChillerNode != 0)
            {
                chillerCount++;
            }

            node.EutecticFreezeTempK = ComputeEutecticFreezeTempK(node.SalinityMassFraction);

            // Sample surrounding UnifiedPotentialField / IVoxelVolume thermal & phase environment
            SampleAndCoupleVoxelNeighborhood(
                ref node,
                ref _phaseEnergyAccumulatorKj[i],
                microTickIndex,
                voxelVolume,
                unifiedField,
                out float envTempK,
                out float envMoisture01,
                out float heatConductanceKwPerK,
                out int voxelsSampled,
                out int newlyFrozen);

            coupledVoxels += voxelsSampled;
            frozenVoxels += newlyFrozen;

            float externalThermalFlux = 0.0f;
            if (fluxBus != null)
            {
                externalThermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                float shockwaveFlux = fluxBus.Sample(node.Position, CausalFluxKind.KineticShockwave, microTickIndex);
                if (float.IsFinite(shockwaveFlux) && shockwaveFlux > 0.0f)
                {
                    float shockDeltaKpa = Math.Clamp(shockwaveFlux * 35.0f, 0.0f, 600.0f) * FixedDeltaTime;
                    node.PressureKpa = Math.Clamp(node.PressureKpa + shockDeltaKpa, AtmosphericPressureKpa, BurstPressureKpa * 1.25f);
                }
            }

            if (node.IsBurst)
            {
                // Ruptured pipe vents pressurized brine enthalpy and loses circulation
                float excessKpa = MathF.Max(0.0f, node.PressureKpa - AtmosphericPressureKpa);
                float ventKw = excessKpa * 0.085f;
                float ventedDeltaKj = ventKw * FixedDeltaTime;
                node.VentedEnthalpyKj += ventedDeltaKj;
                node.PressureKpa = MathF.Max(AtmosphericPressureKpa, node.PressureKpa - (excessKpa * 3.5f * FixedDeltaTime));
                node.PressureDropKpa = 0.0f;
                node.MassFlowKgPerSec = 0.0f;
                node.ReynoldsNumber = 0.0f;
                node.EnthalpyFluxKw = -ventKw;

                if (unifiedField != null && ventedDeltaKj > 0.0f)
                {
                    unifiedField.AddThermalEnthalpy(
                        (int)MathF.Floor(node.Position.X),
                        (int)MathF.Floor(node.Position.Y),
                        (int)MathF.Floor(node.Position.Z),
                        ventedDeltaKj * 1000.0f);
                }

                // Brine remaining in ruptured line equilibrates toward cavern temperature
                node.BrineTempK += (envTempK - node.BrineTempK) * Math.Clamp(0.45f * FixedDeltaTime, 0.0f, 1.0f);
                if (node.BrineTempK > 274.0f)
                {
                    node.FrostThicknessMm = MathF.Max(0.0f, node.FrostThicknessMm - (1.8f * FixedDeltaTime));
                }

                _scratchAdvectedTempK[i] = node.BrineTempK;
                _scratchAdvectedPressureKpa[i] = node.PressureKpa;
                _scratchAdvectedFlowKgPerSec[i] = 0.0f;
            }
            else
            {
                // Brine thermophysical properties
                float densityKgM3 = 1000.0f + (750.0f * node.SalinityMassFraction);
                float subZeroDelta = MathF.Max(0.0f, 273.15f - node.BrineTempK);
                float dynamicViscosityPaS = 0.00179f * MathF.Exp(0.028f * subZeroDelta) * (1.0f + (1.85f * node.SalinityMassFraction));

                // Slush viscosity surge if approaching eutectic crystallization
                float marginAboveFreezeK = node.BrineTempK - node.EutecticFreezeTempK;
                float slushThrottle = 1.0f;
                if (marginAboveFreezeK < 1.5f)
                {
                    float slushFrac = Math.Clamp((1.5f - marginAboveFreezeK) / 3.0f, 0.0f, 0.92f);
                    slushThrottle = 1.0f - (0.78f * slushFrac);
                    dynamicViscosityPaS *= 1.0f + (8.0f * slushFrac);
                }

                float diameterM = MathF.Max(0.08f, node.PipeRadiusM * 2.0f);
                float areaM2 = MathF.PI * node.PipeRadiusM * node.PipeRadiusM;

                float targetFlow = (node.IsChillerNode != 0 ? 2.60f : MathF.Max(0.35f, node.MassFlowKgPerSec)) * slushThrottle;
                node.MassFlowKgPerSec += (targetFlow - node.MassFlowKgPerSec) * Math.Clamp(2.5f * FixedDeltaTime, 0.0f, 1.0f);

                float velocityMps = node.MassFlowKgPerSec / MathF.Max(1.0f, densityKgM3 * areaM2);
                float reynolds = (densityKgM3 * velocityMps * diameterM) / MathF.Max(1e-5f, dynamicViscosityPaS);
                node.ReynoldsNumber = reynolds;

                // Darcy-Weisbach friction factor (laminar Re < 2300, smooth blend, Blasius turbulent Re > 4000)
                float frictionFactor = ComputeDarcyFrictionFactor(reynolds);
                float segLengthM = ResolveSegmentLengthM(nodes, i);
                float deltaPPa = frictionFactor * (segLengthM / diameterM) * 0.5f * densityKgM3 * velocityMps * velocityMps;
                node.PressureDropKpa = deltaPPa * 0.001f;

                if (node.IsChillerNode != 0)
                {
                    float pumpGain = (PumpHeaderPressureKpa - node.PressureKpa) * 3.0f * FixedDeltaTime;
                    node.PressureKpa = MathF.Max(AtmosphericPressureKpa, node.PressureKpa + pumpGain - (node.PressureDropKpa * FixedDeltaTime));
                }

                // Thermal exchange: environment heat ingress + causal thermal flux + chiller heat rejection
                float causalThermalLoadKw = (float.IsFinite(externalThermalFlux) && externalThermalFlux > 0.0f)
                    ? Math.Clamp(externalThermalFlux * 0.25f, 0.0f, 12.0f)
                    : 0.0f;
                float envHeatKw = (heatConductanceKwPerK * (envTempK - node.BrineTempK)) + causalThermalLoadKw;
                float chillerCoolingKw = 0.0f;
                if (node.IsChillerNode != 0 && node.BrineTempK > _chillerTargetTempK)
                {
                    float deltaTarget = node.BrineTempK - _chillerTargetTempK;
                    chillerCoolingKw = MathF.Min(65.0f, deltaTarget * 4.2f);
                }

                float netHeatKw = envHeatKw - chillerCoolingKw;
                node.EnthalpyFluxKw = envHeatKw;

                float thermalCapKjPerK = SegmentFluidMassKg * BrineSpecificHeatKjKgK;
                node.BrineTempK = Math.Clamp(node.BrineTempK + ((netHeatKw / thermalCapKjPerK) * FixedDeltaTime), 190.0f, 1200.0f);

                // Vapor-lock / thermal expansion overpressure spike when superheated by magma
                if (node.BrineTempK > 373.15f)
                {
                    float superheatK = node.BrineTempK - 373.15f;
                    node.PressureKpa += superheatK * 14.0f * FixedDeltaTime;
                }

                // Exterior frost rime accretion / sublimation
                if (node.BrineTempK < 271.5f && envMoisture01 > 0.05f && envTempK < 330.0f)
                {
                    float frostGrowth = (271.5f - node.BrineTempK) * 0.018f * envMoisture01 * FixedDeltaTime;
                    node.FrostThicknessMm = Math.Clamp(node.FrostThicknessMm + frostGrowth, 0.0f, MaxFrostThicknessMm);
                }
                else if (node.BrineTempK > 274.5f || envTempK > 315.0f)
                {
                    float meltRate = 0.35f + MathF.Max(0.0f, envTempK - 273.15f) * 0.03f;
                    node.FrostThicknessMm = MathF.Max(0.0f, node.FrostThicknessMm - (meltRate * FixedDeltaTime));
                }

                // Freeze-burst & overpressure checks
                if (node.BrineTempK <= node.EutecticFreezeTempK - 1.5f)
                {
                    // Volumetric ice crystal expansion spikes internal pressure and ruptures pipe wall
                    node.PressureKpa = MathF.Max(node.PressureKpa + 950.0f, BurstPressureKpa);
                    node.Status = FrostLineBrineConduitStatus.BurstFrozen;
                    node.VentedEnthalpyKj += 120.0f;
                    node.MassFlowKgPerSec = 0.0f;

                    if (unifiedField != null)
                    {
                        unifiedField.AddThermalEnthalpy(
                            (int)MathF.Floor(node.Position.X),
                            (int)MathF.Floor(node.Position.Y),
                            (int)MathF.Floor(node.Position.Z),
                            120_000.0f);
                    }

                    if (fluxBus != null)
                    {
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            8.5f,
                            8.0f,
                            microTickIndex,
                            CausalFluxKind.Thermal,
                            sourcePillarId: 11));
                    }
                }
                else if (node.PressureKpa >= BurstPressureKpa)
                {
                    float burstVentedKj = MathF.Max(45.0f, (node.PressureKpa - AtmosphericPressureKpa) * 0.15f);
                    node.Status = FrostLineBrineConduitStatus.BurstOverpressure;
                    node.VentedEnthalpyKj += burstVentedKj;
                    node.MassFlowKgPerSec = 0.0f;

                    if (unifiedField != null)
                    {
                        unifiedField.AddThermalEnthalpy(
                            (int)MathF.Floor(node.Position.X),
                            (int)MathF.Floor(node.Position.Y),
                            (int)MathF.Floor(node.Position.Z),
                            burstVentedKj * 1000.0f);
                    }

                    if (fluxBus != null)
                    {
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            6.5f,
                            8.0f,
                            microTickIndex,
                            CausalFluxKind.Thermal,
                            sourcePillarId: 11));
                    }
                }
                else if (node.BrineTempK <= node.EutecticFreezeTempK + 1.5f)
                {
                    node.Status = FrostLineBrineConduitStatus.SlushWarning;
                    node.PressureKpa += (node.EutecticFreezeTempK + 1.5f - node.BrineTempK) * 180.0f * FixedDeltaTime;
                }
                else if (node.FrostThicknessMm >= 1.5f)
                {
                    node.Status = FrostLineBrineConduitStatus.Frosting;
                }
                else
                {
                    node.Status = FrostLineBrineConduitStatus.Nominal;
                }

                if (fluxBus != null && !node.IsBurst && (chillerCoolingKw > 0.5f || newlyFrozen > 0) && (microTickIndex % 10UL) == 0UL)
                {
                    float coolingMag = Math.Clamp((chillerCoolingKw * 0.06f) + (newlyFrozen * 1.2f), 0.35f, 6.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        coolingMag,
                        6.0f,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        sourcePillarId: 11));
                }

                _scratchAdvectedTempK[i] = node.BrineTempK;
                _scratchAdvectedPressureKpa[i] = node.PressureKpa;
                _scratchAdvectedFlowKgPerSec[i] = node.MassFlowKgPerSec;
            }
        }

        // Pass 2: Deterministic loop enthalpy & pressure advection to linked downstream nodes
        for (int i = 0; i < len; i++)
        {
            ref readonly FrostLineBrineConduitNode src = ref nodes[i];
            if (src.IsActive == 0 || src.IsBurst || src.NextNodeId == 0u || src.MassFlowKgPerSec <= 0.001f)
            {
                continue;
            }

            int dstIdx = FindIndexById(nodes, src.NextNodeId);
            if (dstIdx < 0 || dstIdx == i)
            {
                continue;
            }

            ref FrostLineBrineConduitNode dst = ref nodes[dstIdx];
            if (dst.IsActive == 0 || dst.IsBurst)
            {
                continue;
            }

            float advectAlpha = Math.Clamp((_scratchAdvectedFlowKgPerSec[i] * FixedDeltaTime) / SegmentFluidMassKg * 6.0f, 0.0f, 0.45f);
            dst.BrineTempK += (_scratchAdvectedTempK[i] - dst.BrineTempK) * advectAlpha;

            float densityKgM3 = 1000.0f + (750.0f * src.SalinityMassFraction);
            float elevationDeltaM = dst.Position.Y - src.Position.Y;
            float hydrostaticDropKpa = densityKgM3 * GravityMps2 * elevationDeltaM * 0.001f;
            float targetDstPressure = MathF.Max(
                AtmosphericPressureKpa,
                _scratchAdvectedPressureKpa[i] - src.PressureDropKpa - hydrostaticDropKpa);

            if (dst.IsChillerNode == 0)
            {
                dst.PressureKpa += (targetDstPressure - dst.PressureKpa) * Math.Clamp(3.5f * FixedDeltaTime, 0.0f, 0.65f);
                dst.MassFlowKgPerSec += (_scratchAdvectedFlowKgPerSec[i] - dst.MassFlowKgPerSec) * Math.Clamp(3.0f * FixedDeltaTime, 0.0f, 0.50f);
            }
        }

        // Pass 3: Aggregate snapshot telemetry
        for (int i = 0; i < len; i++)
        {
            ref readonly FrostLineBrineConduitNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }

            if (node.IsBurst)
            {
                burstCount++;
            }

            tempSumK += node.BrineTempK;
            if (node.BrineTempK < minTempK) minTempK = node.BrineTempK;
            if (node.PressureKpa > maxPressureKpa) maxPressureKpa = node.PressureKpa;
            totalEnthalpyFluxKw += node.EnthalpyFluxKw;
            totalMassFlow += node.MassFlowKgPerSec;
            totalVentedKj += node.VentedEnthalpyKj;
            totalFrostMm += node.FrostThicknessMm;
        }

        _latestSnapshot = new FrostLineBrineConduitSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            ChillerNodeCount = chillerCount,
            BurstNodeCount = burstCount,
            MeanBrineTempK = activeCount > 0 ? tempSumK / activeCount : AmbientCavernTempK,
            MinBrineTempK = activeCount > 0 ? minTempK : AmbientCavernTempK,
            MaxPressureKpa = maxPressureKpa,
            TotalEnthalpyFluxKw = totalEnthalpyFluxKw,
            TotalMassFlowKgPerSec = totalMassFlow,
            TotalVentedEnthalpyKj = totalVentedKj,
            MeanFrostThicknessMm = activeCount > 0 ? totalFrostMm / activeCount : 0.0f,
            CoupledVoxelsStepped = coupledVoxels,
            VoxelsFrozenCount = frozenVoxels
        };

        PublishSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        FrostLineBrineConduitSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.ChillerTargetTempK = _chillerTargetTempK;
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindIndexById(ReadOnlySpan<FrostLineBrineConduitNode> nodes, uint nodeId)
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
    private static float ResolveSegmentLengthM(ReadOnlySpan<FrostLineBrineConduitNode> nodes, int index)
    {
        uint nextId = nodes[index].NextNodeId;
        if (nextId == 0u)
        {
            return DefaultSegmentLengthM;
        }

        int nextIdx = FindIndexById(nodes, nextId);
        if (nextIdx < 0)
        {
            return DefaultSegmentLengthM;
        }

        float dist = Vector3.Distance(nodes[index].Position, nodes[nextIdx].Position);
        return Math.Clamp(dist, 0.5f, 32.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeDarcyFrictionFactor(float reynolds)
    {
        float re = MathF.Max(1.0f, reynolds);
        if (re < 2300.0f)
        {
            return 64.0f / re;
        }

        float blasiusAt4000 = 0.3164f * MathF.Pow(4000.0f, -0.25f);
        if (re <= 4000.0f)
        {
            float t = (re - 2300.0f) / 1700.0f;
            float laminarAt2300 = 64.0f / 2300.0f;
            return laminarAt2300 + ((blasiusAt4000 - laminarAt2300) * t);
        }

        return 0.3164f * MathF.Pow(re, -0.25f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleAndCoupleVoxelNeighborhood(
        ref FrostLineBrineConduitNode node,
        ref float phaseEnergyAccumulatorKj,
        ulong microTickIndex,
        IVoxelVolume? voxelVolume,
        UnifiedPotentialField? unifiedField,
        out float envTempK,
        out float envMoisture01,
        out float heatConductanceKwPerK,
        out int voxelsSampled,
        out int newlyFrozen)
    {
        newlyFrozen = 0;
        if (voxelVolume == null && unifiedField == null)
        {
            envTempK = AmbientCavernTempK;
            envMoisture01 = 0.48f;
            heatConductanceKwPerK = 0.14f;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int count = 0;
        int waterCount = 0;
        int iceCount = 0;
        int magmaCount = 0;
        int solidCount = 0;
        float tempSumK = 0.0f;
        float moistureSum = 0.0f;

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
                        moistureSum += uCell.SubstrateMoisture01;

                        MaterialId mat = (MaterialId)uCell.MaterialIdRaw;
                        if (mat == MaterialId.LiquidWater || (mat == MaterialId.None && uCell.WaterMassKg > 1.0f))
                        {
                            waterCount++;
                            moistureSum += 1.0f;

                            if (!node.IsBurst && node.BrineTempK < 272.0f)
                            {
                                float deltaT = MathF.Max(0.0f, vTempK - node.BrineTempK);
                                float extractedKj = deltaT * 0.18f * FixedDeltaTime;
                                phaseEnergyAccumulatorKj += extractedKj;

                                if (extractedKj > 0.0f)
                                {
                                    unifiedField.AddThermalEnthalpy(vx, vy, vz, -extractedKj * 1000.0f);
                                }

                                bool hasLatest = unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState cooledCell);
                                float updatedTempK = hasLatest ? cooledCell.TemperatureKelvin : vTempK;

                                if (newlyFrozen < MaxPhaseTransitionsPerNodePerTick &&
                                    (updatedTempK <= 273.15f || phaseEnergyAccumulatorKj >= 1.25f) &&
                                    node.BrineTempK <= 270.0f)
                                {
                                    if (!hasLatest) cooledCell = uCell;
                                    float iceTempK = Math.Clamp(MathF.Min(271.0f, MathF.Max(230.0f, node.BrineTempK + 6.0f)), 220.0f, 272.0f);
                                    float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, cooledCell.WaterMassKg) * 4184.0f);
                                    cooledCell.MaterialIdRaw = (ushort)MaterialId.SolidIce;
                                    cooledCell.Flags = (ushort)((cooledCell.Flags | (ushort)UnifiedCellFlags.Solid | (ushort)UnifiedCellFlags.Active | (ushort)UnifiedCellFlags.InitializedFromVoxel) & ~(ushort)UnifiedCellFlags.Fluid);
                                    cooledCell.ThermalConductivityWmk = 2.22f;
                                    cooledCell.TemperatureKelvin = iceTempK;
                                    cooledCell.ThermalEnthalpyJ = (iceTempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
                                    if (unifiedField.SetCell(vx, vy, vz, in cooledCell))
                                    {
                                        newlyFrozen++;
                                        phaseEnergyAccumulatorKj = MathF.Max(0.0f, phaseEnergyAccumulatorKj - 1.25f);
                                    }
                                }
                            }
                        }
                        else if (mat == MaterialId.LiquidMagma)
                        {
                            magmaCount++;
                            if (!node.IsBurst && node.BrineTempK < 900.0f)
                            {
                                float deltaT = MathF.Max(0.0f, vTempK - node.BrineTempK);
                                float extractedJ = Math.Clamp(deltaT * 0.5f, 0.0f, 12000.0f);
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
                            moistureSum += 0.4f;
                        }
                        else if (uCell.IsSolid)
                        {
                            solidCount++;
                            if (!node.IsBurst && MathF.Abs(vTempK - node.BrineTempK) > 0.05f)
                            {
                                float rockTransferJ = (node.BrineTempK - vTempK) * 20.0f * FixedDeltaTime;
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
                        moistureSum += v.Sliders.MoistureSlider;

                        if (v.Material == MaterialId.LiquidWater)
                        {
                            waterCount++;
                            moistureSum += 1.0f;

                            // Active cold brine extracts heat from water and freezes it into SolidIce
                            if (!node.IsBurst && node.BrineTempK < 272.0f)
                            {
                                float deltaT = MathF.Max(0.0f, vTempK - node.BrineTempK);
                                phaseEnergyAccumulatorKj += deltaT * 0.18f * FixedDeltaTime;

                                if (vTempK > 273.15f && (microTickIndex % 6UL) == 0UL)
                                {
                                    ushort cooledK = (ushort)Math.Clamp((int)MathF.Floor(vTempK - MathF.Max(1.0f, deltaT * 0.08f)), 245, 373);
                                    if (cooledK < v.TemperatureK)
                                    {
                                        UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                                            voxelVolume, vx, vy, vz,
                                            new Voxel(v.Material, cooledK, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders),
                                            unifiedField);
                                    }
                                }

                                if (newlyFrozen < MaxPhaseTransitionsPerNodePerTick &&
                                    (vTempK <= 273.15f || phaseEnergyAccumulatorKj >= 1.25f) &&
                                    node.BrineTempK <= 270.0f)
                                {
                                    ushort iceTempK = (ushort)Math.Clamp((int)MathF.Round(MathF.Min(271.0f, MathF.Max(230.0f, node.BrineTempK + 6.0f))), 220, 272);
                                    if (UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                                        voxelVolume, vx, vy, vz,
                                        Voxel.CreateSolid(MaterialId.SolidIce, iceTempK),
                                        unifiedField))
                                    {
                                        newlyFrozen++;
                                        phaseEnergyAccumulatorKj = MathF.Max(0.0f, phaseEnergyAccumulatorKj - 1.25f);
                                    }
                                }
                            }
                        }
                        else if (v.Material == MaterialId.LiquidMagma)
                        {
                            magmaCount++;
                            if (!node.IsBurst && node.BrineTempK < 900.0f && (microTickIndex % 12UL) == 0UL)
                            {
                                ushort cooledMagmaK = (ushort)Math.Clamp(v.TemperatureK - 4, 950, 1800);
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
                            moistureSum += 0.4f;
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
        envMoisture01 = count > 0 ? Math.Clamp(moistureSum / count, 0.12f, 1.0f) : 0.35f;

        // Higher thermal conductance in liquid/magma strata than dry cavern air
        heatConductanceKwPerK = 0.09f
            + (waterCount * 0.085f)
            + (magmaCount * 0.24f)
            + (iceCount * 0.045f)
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
