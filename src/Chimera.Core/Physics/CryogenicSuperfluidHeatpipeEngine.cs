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
/// Operational regime of a <see cref="CryogenicSuperfluidHeatpipeNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum CryogenicHeatpipeStatus : byte
{
    Offline = 0,
    SuperfluidPumping = 1,
    FountainLocked = 2,
    QuenchBoilOff = 3,
    Warmup = 4
}

/// <summary>
/// Unmanaged cryogenic He-II superfluid heatpipe &amp; thermomechanical fountain node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="CryogenicSuperfluidHeatpipeEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CryogenicSuperfluidHeatpipeNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 PipeAxis;
    public float EvaporatorTempK;
    public float CondenserTempK;
    public float SuperfluidFraction01;
    public float NormalFluidFraction01;
    public float FountainPressurePa;
    public float CounterflowVelocityMs;
    public float CriticalVelocityMs;
    public float HeatExtractionWatts;
    public float AppliedHeatLoadWatts;
    public float BoilOffVentRateKgS;
    public float PipeLengthMeters;
    public float ChannelDiameterM;
    public float CumulativeHeatExtractedKj;
    public float QuenchTimerSec;
    public int CoupledVoxelsSampled;
    public int VoxelsFrozenCount;
    public CryogenicHeatpipeStatus Status;
    public byte IsActive;
    public byte IsQuenched;
    private byte _reserved;

    /// <summary>Thermal gradient across the superfluid heatpipe in Kelvin.</summary>
    public readonly float DeltaTempK => MathF.Max(0.0f, EvaporatorTempK - CondenserTempK);

    /// <summary>True when operating below the He-II lambda point (<c>2.1768 K</c>) with positive superfluid fraction.</summary>
    public readonly bool IsBelowLambda => EvaporatorTempK < CryogenicSuperfluidHeatpipeEngine.LambdaTempK && SuperfluidFraction01 > 0.0f;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="CryogenicSuperfluidHeatpipeEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CryogenicSuperfluidHeatpipeSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int SuperfluidPumpingCount;
    public int FountainLockedCount;
    public int QuenchBoilOffCount;
    public int WarmupCount;
    public float TotalHeatExtractionW;
    public float TotalBoilOffVentKgS;
    public float MeanSuperfluidFraction01;
    public float MeanFountainPressurePa;
    public float MeanEvaporatorTempK;
    public float TotalHeatExtractedKj;
    public int CoupledVoxelsStepped;
    public int TotalVoxelsFrozen;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class CryogenicSuperfluidHeatpipeSnapshotBuffer
{
    public CryogenicSuperfluidHeatpipeSnapshotFrame Frame;
    public readonly CryogenicSuperfluidHeatpipeNode[] Nodes =
        new CryogenicSuperfluidHeatpipeNode[CryogenicSuperfluidHeatpipeEngine.MaxNodes];
    public int NodeCount;

    public void CopyFrom(
        in CryogenicSuperfluidHeatpipeSnapshotFrame frame,
        ReadOnlySpan<CryogenicSuperfluidHeatpipeNode> sourceNodes)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        NodeCount = count;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation He-II cryogenic superfluid heatpipe engine.
/// Models Landau-Tisza two-fluid superfluid fraction below <c>T_lambda = 2.1768 K</c>,
/// London-Gorter thermomechanical fountain pressure, Feynman-Vinen critical velocity quench clamping,
/// and bidirectional thermal/boil-off coupling to <see cref="VoxelWorld"/>,
/// <see cref="UnifiedPotentialField"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class CryogenicSuperfluidHeatpipeEngine
{
    public const int MaxNodes = 16;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    public const float LambdaTempK = 2.1768f;
    public const float MinCryoTempK = 0.85f;
    public const float MaxTempK = 350.0f;
    public const float AmbientCavernTempK = 288.15f;
    public const float HeliumDensityKgM3 = 145.15f;
    public const float LambdaSpecificEntropyJPerKgK = 1550.0f;
    public const float HeliumLatentHeatJPerKg = 20900.0f;
    public const float LandauTiszaExponent = 5.6f;
    public const float MaxLandauVelocityMs = 59.0f;
    public const float HbarOverMassHe4 = 1.588e-8f;
    public const float VortexCoreRadiusM = 1.3e-10f;
    public const float QuenchRecoverySeconds = 2.5f;
    public const int MaxPhaseFreezePerNodePerTick = 2;

    private readonly CryogenicSuperfluidHeatpipeNode[] _nodes = new CryogenicSuperfluidHeatpipeNode[MaxNodes];
    private int _nodeCount;
    private uint _nextNodeId = 1;
    private float _globalHeatLoadScale = 1.0f;
    private CryogenicSuperfluidHeatpipeSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public int NodeCount => _nodeCount;
    public float GlobalHeatLoadScale => _globalHeatLoadScale;
    public ref readonly CryogenicSuperfluidHeatpipeSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<CryogenicSuperfluidHeatpipeNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        _nodeCount = 0;
        _nextNodeId = 1;
        _globalHeatLoadScale = 1.0f;
        _latestFrame = default;
    }

    public void SetGlobalHeatLoadScale(float scale)
    {
        if (!float.IsFinite(scale)) return;
        _globalHeatLoadScale = Math.Clamp(scale, 0.05f, 10.0f);
    }

    public void SetGlobalHeatLoadWatts(float watts)
    {
        if (!float.IsFinite(watts)) return;
        float clamped = Math.Clamp(watts, 0.0f, 5000.0f);
        Span<CryogenicSuperfluidHeatpipeNode> span = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < span.Length; i++)
        {
            span[i].AppliedHeatLoadWatts = clamped;
        }
    }

    public uint RegisterHeatpipe(
        Vector3 position,
        Vector3 pipeAxis,
        float appliedHeatLoadWatts = 180.0f,
        float pipeLengthMeters = 2.4f,
        float channelDiameterM = 0.012f)
    {
        if (_nodeCount >= MaxNodes) return 0;

        uint id = _nextNodeId++;
        Vector3 axis = pipeAxis.LengthSquared() > 1e-6f
            ? Vector3.Normalize(pipeAxis)
            : Vector3.UnitY;

        float safeHeatLoad = float.IsFinite(appliedHeatLoadWatts)
            ? Math.Clamp(appliedHeatLoadWatts, 0.0f, 5000.0f)
            : 180.0f;
        float safeLength = float.IsFinite(pipeLengthMeters)
            ? Math.Clamp(pipeLengthMeters, 0.5f, 12.0f)
            : 2.4f;
        float safeDiameter = float.IsFinite(channelDiameterM)
            ? Math.Clamp(channelDiameterM, 0.001f, 0.15f)
            : 0.012f;

        const float initialCondenserK = 1.45f;
        const float initialEvaporatorK = 1.88f;
        float sf = ComputeLandauTiszaSuperfluidFraction(initialEvaporatorK);
        float vc = ComputeCriticalVelocityMs(safeDiameter, sf);

        ref CryogenicSuperfluidHeatpipeNode node = ref _nodes[_nodeCount];
        node = new CryogenicSuperfluidHeatpipeNode
        {
            NodeId = id,
            Position = position,
            PipeAxis = axis,
            EvaporatorTempK = initialEvaporatorK,
            CondenserTempK = initialCondenserK,
            SuperfluidFraction01 = sf,
            NormalFluidFraction01 = 1.0f - sf,
            FountainPressurePa = ComputeLondonGorterFountainPressurePa(initialCondenserK, initialEvaporatorK),
            CounterflowVelocityMs = 0.0f,
            CriticalVelocityMs = vc,
            HeatExtractionWatts = 0.0f,
            AppliedHeatLoadWatts = safeHeatLoad,
            BoilOffVentRateKgS = 0.0f,
            PipeLengthMeters = safeLength,
            ChannelDiameterM = safeDiameter,
            Status = CryogenicHeatpipeStatus.SuperfluidPumping,
            IsActive = 1,
            IsQuenched = 0
        };

        _nodeCount++;
        return id;
    }

    public bool TrySetHeatLoad(uint nodeId, float watts)
    {
        if (!float.IsFinite(watts)) return false;
        int idx = FindNodeIndex(nodeId);
        if (idx < 0) return false;
        _nodes[idx].AppliedHeatLoadWatts = Math.Clamp(watts, 0.0f, 5000.0f);
        return true;
    }

    public bool TryResetQuench(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0) return false;
        _nodes[idx].IsQuenched = 0;
        _nodes[idx].QuenchTimerSec = 0.0f;
        _nodes[idx].EvaporatorTempK = MathF.Min(_nodes[idx].EvaporatorTempK, 1.90f);
        return true;
    }

    public bool TryGetNode(uint nodeId, out CryogenicSuperfluidHeatpipeNode node)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            node = default;
            return false;
        }
        node = _nodes[idx];
        return true;
    }

    private int FindNodeIndex(uint nodeId)
    {
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].NodeId == nodeId) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Analytical Landau-Tisza, London-Gorter & Critical Velocity Physics
    // ------------------------------------------------------------------------

    /// <summary>
    /// Computes the Landau-Tisza two-fluid superfluid mass fraction <c>rho_s / rho</c>
    /// below the Helium-4 lambda point (<c>T_lambda = 2.1768 K</c>):
    /// <c>1 - (T / T_lambda)^5.6</c> for <c>0 &lt;= T &lt; T_lambda</c>, and <c>0</c> at or above <c>T_lambda</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeLandauTiszaSuperfluidFraction(float tempK)
    {
        if (!float.IsFinite(tempK) || tempK >= LambdaTempK)
        {
            return 0.0f;
        }
        if (tempK <= 0.0f)
        {
            return 1.0f;
        }

        float ratio = tempK / LambdaTempK;
        float normalFraction = MathF.Pow(ratio, LandauTiszaExponent);
        return Math.Clamp(1.0f - normalFraction, 0.0f, 1.0f);
    }

    /// <summary>
    /// Computes the London-Gorter thermomechanical fountain pressure <c>Delta P_f = rho * s * Delta T</c> (in Pascals)
    /// across a superleak porous plug between <paramref name="coldTempK"/> and <paramref name="hotTempK"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeLondonGorterFountainPressurePa(float coldTempK, float hotTempK)
    {
        if (!float.IsFinite(coldTempK) || !float.IsFinite(hotTempK))
        {
            return 0.0f;
        }
        if (coldTempK >= LambdaTempK || hotTempK <= coldTempK)
        {
            return 0.0f;
        }

        float clampedCold = Math.Clamp(coldTempK, 0.0f, LambdaTempK);
        float clampedHot = Math.Clamp(hotTempK, clampedCold, LambdaTempK);
        float deltaT = clampedHot - clampedCold;
        if (deltaT <= 0.0f)
        {
            return 0.0f;
        }

        float meanT = 0.5f * (clampedCold + clampedHot);
        float specificEntropy = LambdaSpecificEntropyJPerKgK * MathF.Pow(meanT / LambdaTempK, LandauTiszaExponent);
        return MathF.Max(0.0f, HeliumDensityKgM3 * specificEntropy * deltaT);
    }

    /// <summary>
    /// Computes the superfluid critical velocity <c>v_c</c> (m/s) combining Feynman-Vinen
    /// quantized vortex nucleation scaling with superfluid fraction clamping.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCriticalVelocityMs(float channelDiameterM, float superfluidFraction)
    {
        if (!float.IsFinite(channelDiameterM) || !float.IsFinite(superfluidFraction))
        {
            return 0.0f;
        }

        float safeFraction = Math.Clamp(superfluidFraction, 0.0f, 1.0f);
        if (safeFraction <= 1e-5f)
        {
            return 0.0f;
        }

        float safeDiameter = Math.Clamp(channelDiameterM, 1e-4f, 0.5f);
        float logTerm = MathF.Max(1.0f, MathF.Log(safeDiameter / VortexCoreRadiusM));
        // Mesoscopic capillary-bundle effective critical counterflow velocity (m/s)
        float feynmanBase = (HbarOverMassHe4 / safeDiameter) * logTerm * 1200.0f;
        return Math.Clamp(feynmanBase * safeFraction, 0.0f, MaxLandauVelocityMs);
    }

    /// <summary>
    /// Clamps requested superfluid counterflow velocity against <paramref name="criticalVelocityMs"/>
    /// and flags a critical-velocity quench whenever <paramref name="superfluidFraction"/> collapses
    /// or counterflow exceeds <paramref name="criticalVelocityMs"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ClampCounterflowVelocity(
        float requestedVelocityMs,
        float criticalVelocityMs,
        float superfluidFraction,
        out bool isQuenched)
    {
        if (!float.IsFinite(requestedVelocityMs) ||
            !float.IsFinite(criticalVelocityMs) ||
            !float.IsFinite(superfluidFraction) ||
            superfluidFraction <= 1e-4f ||
            criticalVelocityMs <= 1e-6f)
        {
            isQuenched = true;
            return 0.0f;
        }

        float absVel = MathF.Max(0.0f, requestedVelocityMs);
        if (absVel > criticalVelocityMs)
        {
            isQuenched = true;
            return criticalVelocityMs;
        }

        isQuenched = false;
        return absVel;
    }

    // ------------------------------------------------------------------------
    // 60 Hz Simulation Step
    // ------------------------------------------------------------------------

    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld,
        CausalFluxBus? fluxBus = null,
        UnifiedPotentialField? unifiedField = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;

        int activeCount = 0;
        int pumpingCount = 0;
        int fountainLockedCount = 0;
        int quenchCount = 0;
        int warmupCount = 0;
        float totalExtractionW = 0.0f;
        float totalBoilOffKgS = 0.0f;
        float sumSuperfluid = 0.0f;
        float sumFountainPa = 0.0f;
        float sumEvapTempK = 0.0f;
        float totalExtractedKj = 0.0f;
        int coupledVoxels = 0;
        int totalFrozen = 0;

        Span<CryogenicSuperfluidHeatpipeNode> nodes = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref CryogenicSuperfluidHeatpipeNode node = ref nodes[i];
            if (node.IsActive == 0) continue;
            activeCount++;

            float fluxThermal = fluxBus != null
                ? fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex)
                : 0.0f;
            float safeFluxThermal = float.IsFinite(fluxThermal) && fluxThermal > 0.0f
                ? Math.Clamp(fluxThermal, 0.0f, 500.0f)
                : 0.0f;

            // Sample local voxel/potential-field environment around evaporator and apply cryogenic cooling
            StepEnvironmentCoupling(
                ref node,
                microTickIndex,
                voxelWorld,
                unifiedField,
                out float envHeatLoadW,
                out int sampledVoxels,
                out int frozenThisTick);

            node.CoupledVoxelsSampled = sampledVoxels;
            node.VoxelsFrozenCount += frozenThisTick;
            coupledVoxels += sampledVoxels;
            totalFrozen += frozenThisTick;

            float effectiveHeatLoadW = Math.Clamp(
                (node.AppliedHeatLoadWatts * _globalHeatLoadScale) + envHeatLoadW + (safeFluxThermal * 3.5f),
                0.0f,
                8000.0f);

            // Sub-cooling condenser sink held near 1.35 K unless stressed by heavy heat load
            float condenserTargetK = Math.Clamp(1.32f + (effectiveHeatLoadW * 0.00055f), MinCryoTempK, 2.30f);
            node.CondenserTempK += (condenserTargetK - node.CondenserTempK) * Math.Clamp(1.6f * FixedDeltaTime, 0.0f, 1.0f);

            // Update evaporator thermal response from incoming load minus pumped heat
            float crossSectionAreaM2 = MathF.PI * 0.25f * node.ChannelDiameterM * node.ChannelDiameterM;
            float preSuperfluid = ComputeLandauTiszaSuperfluidFraction(node.EvaporatorTempK);
            float preVc = ComputeCriticalVelocityMs(node.ChannelDiameterM, preSuperfluid);

            // Two-fluid normal component velocity v_n ~ q / (rho * s * T)
            float localEntropy = MathF.Max(
                15.0f,
                LambdaSpecificEntropyJPerKgK * MathF.Pow(Math.Clamp(node.EvaporatorTempK / LambdaTempK, 0.05f, 1.0f), LandauTiszaExponent));
            float heatFluxWPerM2 = effectiveHeatLoadW / MathF.Max(1e-6f, crossSectionAreaM2);
            float requestedCounterflowMs = heatFluxWPerM2 / (HeliumDensityKgM3 * localEntropy * MathF.Max(0.5f, node.EvaporatorTempK) * 18.0f);

            float clampedCounterflowMs = ClampCounterflowVelocity(
                requestedCounterflowMs,
                preVc,
                preSuperfluid,
                out bool criticalQuench);

            if (criticalQuench)
            {
                node.IsQuenched = 1;
                node.QuenchTimerSec = QuenchRecoverySeconds;
            }
            else if (node.IsQuenched != 0)
            {
                node.QuenchTimerSec = MathF.Max(0.0f, node.QuenchTimerSec - FixedDeltaTime);
                if (node.QuenchTimerSec <= 0.0f && node.EvaporatorTempK < LambdaTempK - 0.08f)
                {
                    node.IsQuenched = 0;
                }
            }

            if (node.IsQuenched != 0)
            {
                // Boil-off film boiling spikes evaporator temperature above T_lambda and vents helium vapor
                float quenchHeatSpikeK = Math.Clamp(2.35f + (effectiveHeatLoadW * 0.0028f), LambdaTempK + 0.1f, 18.0f);
                node.EvaporatorTempK += (quenchHeatSpikeK - node.EvaporatorTempK) * Math.Clamp(2.2f * FixedDeltaTime, 0.0f, 1.0f);
                node.SuperfluidFraction01 = ComputeLandauTiszaSuperfluidFraction(node.EvaporatorTempK);
                node.NormalFluidFraction01 = 1.0f - node.SuperfluidFraction01;
                node.CriticalVelocityMs = ComputeCriticalVelocityMs(node.ChannelDiameterM, node.SuperfluidFraction01);
                node.CounterflowVelocityMs = 0.0f;
                node.FountainPressurePa = 0.0f;
                node.HeatExtractionWatts = 0.0f;
                node.BoilOffVentRateKgS = Math.Clamp(effectiveHeatLoadW / HeliumLatentHeatJPerKg, 0.001f, 0.65f);
                node.Status = CryogenicHeatpipeStatus.QuenchBoilOff;
                quenchCount++;

                if (fluxBus != null)
                {
                    Vector3 ventPos = node.Position + (node.PipeAxis * (node.PipeLengthMeters * 0.5f));
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        ventPos,
                        magnitude: Math.Clamp(node.BoilOffVentRateKgS * 140.0f, 1.0f, 90.0f),
                        radiusMeters: 4.5f,
                        emittedTick: microTickIndex,
                        kind: CausalFluxKind.HydrologyPressure,
                        sourcePillarId: 11));
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        ventPos,
                        magnitude: Math.Clamp(effectiveHeatLoadW * 0.04f, 0.5f, 50.0f),
                        radiusMeters: 3.5f,
                        emittedTick: microTickIndex,
                        kind: CausalFluxKind.KineticShockwave,
                        sourcePillarId: 11));
                }
            }
            else
            {
                // Superfluid counterflow clamps evaporator below lambda point while pumping heat to condenser
                float targetEvapK = Math.Clamp(
                    node.CondenserTempK + 0.14f + (effectiveHeatLoadW * 0.0011f),
                    MinCryoTempK,
                    LambdaTempK - 0.02f);
                node.EvaporatorTempK += (targetEvapK - node.EvaporatorTempK) * Math.Clamp(1.4f * FixedDeltaTime, 0.0f, 1.0f);

                node.SuperfluidFraction01 = ComputeLandauTiszaSuperfluidFraction(node.EvaporatorTempK);
                node.NormalFluidFraction01 = 1.0f - node.SuperfluidFraction01;
                node.CriticalVelocityMs = ComputeCriticalVelocityMs(node.ChannelDiameterM, node.SuperfluidFraction01);
                node.CounterflowVelocityMs = clampedCounterflowMs;
                node.FountainPressurePa = ComputeLondonGorterFountainPressurePa(node.CondenserTempK, node.EvaporatorTempK);
                node.BoilOffVentRateKgS = 0.0f;

                float maxPumpW = MathF.Max(25.0f, node.CriticalVelocityMs * crossSectionAreaM2 * HeliumDensityKgM3 * localEntropy * node.EvaporatorTempK * 18.0f);
                node.HeatExtractionWatts = Math.Clamp(effectiveHeatLoadW, 0.0f, maxPumpW);
                node.CumulativeHeatExtractedKj += node.HeatExtractionWatts * 0.001f * FixedDeltaTime;

                if (node.SuperfluidFraction01 <= 0.02f)
                {
                    node.Status = CryogenicHeatpipeStatus.Warmup;
                    warmupCount++;
                }
                else if (node.FountainPressurePa >= 1800.0f)
                {
                    node.Status = CryogenicHeatpipeStatus.FountainLocked;
                    fountainLockedCount++;
                }
                else
                {
                    node.Status = CryogenicHeatpipeStatus.SuperfluidPumping;
                    pumpingCount++;
                }

                // Condenser end rejects extracted heat into CausalFluxBus & UnifiedPotentialField
                if (node.HeatExtractionWatts > 1.0f)
                {
                    Vector3 condenserPos = node.Position + (node.PipeAxis * node.PipeLengthMeters);
                    unifiedField?.AddThermalEnthalpy(
                        (int)MathF.Floor(condenserPos.X),
                        (int)MathF.Floor(condenserPos.Y),
                        (int)MathF.Floor(condenserPos.Z),
                        node.HeatExtractionWatts * FixedDeltaTime);

                    if (fluxBus != null && (microTickIndex % 4UL) == 0UL)
                    {
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            condenserPos,
                            magnitude: Math.Clamp(node.HeatExtractionWatts * 0.025f, 0.2f, 45.0f),
                            radiusMeters: 3.0f,
                            emittedTick: microTickIndex,
                            kind: CausalFluxKind.Thermal,
                            sourcePillarId: 11));
                    }
                }
            }

            totalExtractionW += node.HeatExtractionWatts;
            totalBoilOffKgS += node.BoilOffVentRateKgS;
            sumSuperfluid += node.SuperfluidFraction01;
            sumFountainPa += node.FountainPressurePa;
            sumEvapTempK += node.EvaporatorTempK;
            totalExtractedKj += node.CumulativeHeatExtractedKj;
        }

        _latestFrame = new CryogenicSuperfluidHeatpipeSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            SuperfluidPumpingCount = pumpingCount,
            FountainLockedCount = fountainLockedCount,
            QuenchBoilOffCount = quenchCount,
            WarmupCount = warmupCount,
            TotalHeatExtractionW = totalExtractionW,
            TotalBoilOffVentKgS = totalBoilOffKgS,
            MeanSuperfluidFraction01 = activeCount > 0 ? sumSuperfluid / activeCount : 0.0f,
            MeanFountainPressurePa = activeCount > 0 ? sumFountainPa / activeCount : 0.0f,
            MeanEvaporatorTempK = activeCount > 0 ? sumEvapTempK / activeCount : 0.0f,
            TotalHeatExtractedKj = totalExtractedKj,
            CoupledVoxelsStepped = coupledVoxels,
            TotalVoxelsFrozen = totalFrozen
        };
    }

    public void CaptureSnapshot(CryogenicSuperfluidHeatpipeSnapshotBuffer targetBuffer)
    {
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount));
    }

    private static void StepEnvironmentCoupling(
        ref CryogenicSuperfluidHeatpipeNode node,
        ulong microTickIndex,
        VoxelWorld? voxelWorld,
        UnifiedPotentialField? unifiedField,
        out float envHeatLoadW,
        out int sampledCount,
        out int frozenCount)
    {
        envHeatLoadW = 0.0f;
        sampledCount = 0;
        frozenCount = 0;

        if (voxelWorld == null && unifiedField == null) return;

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        bool canCool = node.IsQuenched == 0 && node.IsActive != 0;

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int vx = cx + dx;
                    int vy = cy + dy;
                    int vz = cz + dz;

                    Voxel v = voxelWorld != null ? voxelWorld.GetVoxel(vx, vy, vz) : Voxel.Air;
                    if (v.Material == MaterialId.None) continue;

                    sampledCount++;
                    float vTempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                    if (v.Material == MaterialId.LiquidMagma && vTempK < 900.0f) vTempK = 1050.0f;

                    float deltaEnvK = MathF.Max(0.0f, vTempK - node.EvaporatorTempK);
                    envHeatLoadW += deltaEnvK * 0.045f;

                    if (!canCool) continue;

                    float extractJ = Math.Clamp(deltaEnvK * 0.55f * FixedDeltaTime, 0.0f, 120.0f);
                    if (extractJ > 0.0f)
                    {
                        unifiedField?.AddThermalEnthalpy(vx, vy, vz, -extractJ);
                    }

                    if (voxelWorld != null &&
                        frozenCount < MaxPhaseFreezePerNodePerTick &&
                        v.Material == MaterialId.LiquidWater &&
                        (vTempK <= 274.0f || (microTickIndex % 15UL) == 0UL))
                    {
                        ushort iceTempK = (ushort)Math.Clamp((int)MathF.Round(MathF.Min(271.0f, vTempK - 2.0f)), 180, 271);
                        if (UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                            voxelWorld,
                            vx, vy, vz,
                            Voxel.CreateSolid(MaterialId.SolidIce, iceTempK),
                            unifiedField))
                        {
                            frozenCount++;
                        }
                    }
                    else if (voxelWorld != null &&
                             frozenCount < MaxPhaseFreezePerNodePerTick &&
                             v.Material == MaterialId.LiquidMagma &&
                             (microTickIndex % 20UL) == 0UL)
                    {
                        ushort cooledMagmaK = (ushort)Math.Clamp(v.TemperatureK - 8, 950, 1800);
                        Voxel nextVoxel = cooledMagmaK <= 1020
                            ? Voxel.CreateSolid(MaterialId.RockObsidian, cooledMagmaK)
                            : new Voxel(v.Material, cooledMagmaK, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders);
                        if (UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                            voxelWorld,
                            vx, vy, vz,
                            in nextVoxel,
                            unifiedField))
                        {
                            frozenCount++;
                        }
                    }
                }
            }
        }
    }
}
