using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and harmonic-timing state of an <see cref="AstralTideChronometerNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum AstralTideChronometerStatus : byte
{
    Dormant = 0,
    EbbPhase = 1,
    SlackTide = 2,
    FloodSurge = 3,
    HarmonicResonance = 4,
    EscapementDrift = 5
}

/// <summary>
/// Celestial tide phase quadrant tracked by an astral tide chronometer.
/// </summary>
public enum AstralTidePhaseBand : byte
{
    LowEbb = 0,
    RisingFlood = 1,
    HighSpring = 2,
    RecedingEbb = 3
}

/// <summary>
/// Subterranean sluice gate timing posture commanded by an astral tide chronometer.
/// </summary>
public enum SluiceGateState : byte
{
    Closed = 0,
    Throttled = 1,
    Open = 2
}

/// <summary>
/// Unmanaged astral tide chronometer &amp; harmonic pendulum anchor state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="AstralTideChronometerEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AstralTideChronometerNode
{
    public uint NodeId;
    public Vector3 Position;
    public float PendulumLengthMeters;
    public float PendulumAngleRad;
    public float PendulumAngularVelRadPerSec;
    public float SpringTension01;
    public float EscapementDriftSec;
    public float AstralPhaseRad;
    public float PredictedTideHeadMeters;
    public float MeasuredFluidHeadMeters;
    public float SluiceThresholdMeters;
    public float SluiceAperture01;
    public float HarmonicResonance01;
    public float TideSurgeRateMetersPerSec;
    public float LunarAlignmentFactor;
    public float SolarAlignmentFactor;
    public float CumulativeTideCycles;
    public int CoupledVoxelsSampled;
    public AstralTideChronometerStatus Status;
    public AstralTidePhaseBand PhaseBand;
    public SluiceGateState SluiceState;
    public byte IsActive;

    /// <summary>True when the chronometer predicts or observes a cavern flood surge.</summary>
    public readonly bool IsFloodSurgeAlert => Status == AstralTideChronometerStatus.FloodSurge;

    /// <summary>True when the harmonic pendulum is locked in resonance with the celestial tide drive.</summary>
    public readonly bool IsResonant => HarmonicResonance01 >= AstralTideChronometerEngine.ResonanceThreshold01;

    /// <summary>Signed difference between predicted tidal head and measured cavern fluid head in meters.</summary>
    public readonly float PredictionErrorMeters => PredictedTideHeadMeters - MeasuredFluidHeadMeters;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="AstralTideChronometerEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AstralTideChronometerSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int FloodSurgeCount;
    public int HarmonicResonanceCount;
    public int EscapementDriftCount;
    public float MeanPredictedTideHeadMeters;
    public float MeanMeasuredFluidHeadMeters;
    public float MeanHarmonicResonance01;
    public float MeanEscapementDriftSec;
    public float GlobalAstralPhaseRad;
    public float TotalTideCycles;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <c>DoubleBufferedSnapshot&lt;T&gt;</c>
/// without steady-state heap allocations.
/// </summary>
public sealed class AstralTideChronometerSnapshotBuffer
{
    public AstralTideChronometerSnapshotFrame Frame;
    public readonly AstralTideChronometerNode[] Nodes =
        new AstralTideChronometerNode[AstralTideChronometerEngine.MaxNodes];
    public int NodeCount;

    public void CopyFrom(
        in AstralTideChronometerSnapshotFrame frame,
        ReadOnlySpan<AstralTideChronometerNode> sourceNodes)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        NodeCount = count;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation astral tide chronometer engine.
/// Tracks dual lunar-solar celestial tide phases, harmonic pendulum anchor resonance,
/// spring-escapement drift under seismic strain, and cavern flood-tide / sluice timing coupled to
/// <see cref="VoxelWorld"/>, <see cref="DfPressurizedHydrologyEngine"/>,
/// <see cref="UnifiedPotentialField"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class AstralTideChronometerEngine
{
    public const int MaxNodes = 16;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    public const float GravityMs2 = 9.81f;
    public const float LunarPeriodSeconds = 96.0f;
    public const float SolarPeriodSeconds = 192.0f;
    public const float MinPendulumLengthMeters = 0.45f;
    public const float MaxPendulumLengthMeters = 4.00f;
    public const float DefaultPendulumLengthMeters = 1.25f;
    public const float ResonanceThreshold01 = 0.72f;
    public const float FloodSurgeThresholdMeters = 2.25f;
    public const float DriftAlertSeconds = 0.45f;
    public const float BaseTideAmplitudeMeters = 2.60f;

    private readonly AstralTideChronometerNode[] _nodes = new AstralTideChronometerNode[MaxNodes];
    private int _nodeCount;
    private uint _nextNodeId = 1;
    private float _globalAstralTempoScale = 1.0f;
    private AstralTideChronometerSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public int NodeCount => _nodeCount;
    public float GlobalAstralTempoScale => _globalAstralTempoScale;
    public ref readonly AstralTideChronometerSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<AstralTideChronometerNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        _nodeCount = 0;
        _nextNodeId = 1;
        _globalAstralTempoScale = 1.0f;
        _latestFrame = default;
    }

    public void SetGlobalAstralTempoScale(float scale)
    {
        if (!float.IsFinite(scale)) return;
        _globalAstralTempoScale = Math.Clamp(scale, 0.1f, 8.0f);
    }

    public uint RegisterChronometer(
        Vector3 position,
        float pendulumLengthMeters = DefaultPendulumLengthMeters,
        float springTension01 = 0.80f,
        float sluiceThresholdMeters = 2.00f)
    {
        if (_nodeCount >= MaxNodes) return 0;
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
        {
            return 0;
        }

        float safeLength = float.IsFinite(pendulumLengthMeters)
            ? Math.Clamp(pendulumLengthMeters, MinPendulumLengthMeters, MaxPendulumLengthMeters)
            : DefaultPendulumLengthMeters;
        float safeTension = float.IsFinite(springTension01)
            ? Math.Clamp(springTension01, 0.05f, 1.0f)
            : 0.80f;
        float safeThreshold = float.IsFinite(sluiceThresholdMeters)
            ? Math.Clamp(sluiceThresholdMeters, 0.5f, 8.0f)
            : 2.00f;

        uint id = _nextNodeId++;
        ref AstralTideChronometerNode node = ref _nodes[_nodeCount];
        node = new AstralTideChronometerNode
        {
            NodeId = id,
            Position = position,
            PendulumLengthMeters = safeLength,
            PendulumAngleRad = 0.18f,
            PendulumAngularVelRadPerSec = 0.0f,
            SpringTension01 = safeTension,
            EscapementDriftSec = 0.0f,
            AstralPhaseRad = 0.0f,
            PredictedTideHeadMeters = 0.8f,
            MeasuredFluidHeadMeters = 0.0f,
            SluiceThresholdMeters = safeThreshold,
            SluiceAperture01 = 0.0f,
            HarmonicResonance01 = 0.5f,
            TideSurgeRateMetersPerSec = 0.0f,
            LunarAlignmentFactor = 0.0f,
            SolarAlignmentFactor = 0.0f,
            CumulativeTideCycles = 0.0f,
            CoupledVoxelsSampled = 0,
            Status = AstralTideChronometerStatus.Dormant,
            PhaseBand = AstralTidePhaseBand.LowEbb,
            SluiceState = SluiceGateState.Closed,
            IsActive = 1
        };

        _nodeCount++;
        return id;
    }

    public bool TryTunePendulum(uint nodeId, float targetLengthMeters, float springTension01 = -1.0f)
    {
        if (!float.IsFinite(targetLengthMeters)) return false;
        int idx = FindNodeIndex(nodeId);
        if (idx < 0) return false;

        _nodes[idx].PendulumLengthMeters = Math.Clamp(
            targetLengthMeters,
            MinPendulumLengthMeters,
            MaxPendulumLengthMeters);

        if (float.IsFinite(springTension01) && springTension01 >= 0.0f)
        {
            _nodes[idx].SpringTension01 = Math.Clamp(springTension01, 0.05f, 1.0f);
        }

        // Tuning a pendulum anchor re-zeroes mechanical escapement bias
        _nodes[idx].EscapementDriftSec *= 0.25f;
        return true;
    }

    public bool TryWindEscapement(uint nodeId, float springBoost01 = 0.30f)
    {
        if (!float.IsFinite(springBoost01)) return false;
        int idx = FindNodeIndex(nodeId);
        if (idx < 0) return false;

        _nodes[idx].SpringTension01 = Math.Clamp(_nodes[idx].SpringTension01 + MathF.Abs(springBoost01), 0.05f, 1.0f);
        _nodes[idx].EscapementDriftSec *= 0.15f;
        return true;
    }

    public bool TrySetSluiceThreshold(uint nodeId, float thresholdMeters)
    {
        if (!float.IsFinite(thresholdMeters)) return false;
        int idx = FindNodeIndex(nodeId);
        if (idx < 0) return false;

        _nodes[idx].SluiceThresholdMeters = Math.Clamp(thresholdMeters, 0.5f, 8.0f);
        return true;
    }

    public bool TryGetNode(uint nodeId, out AstralTideChronometerNode node)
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
    // Analytical Celestial-Tide Potential, Harmonic Pendulum & Sluice Timing
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputePendulumNaturalFrequency(float lengthMeters)
    {
        float safeLength = float.IsFinite(lengthMeters)
            ? Math.Clamp(lengthMeters, MinPendulumLengthMeters, MaxPendulumLengthMeters)
            : DefaultPendulumLengthMeters;
        return MathF.Sqrt(GravityMs2 / safeLength);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCelestialTidePotential(
        ulong microTickIndex,
        float tempoScale,
        out float lunarTerm,
        out float solarTerm,
        out float wrappedPhaseRad)
    {
        float safeScale = float.IsFinite(tempoScale) ? Math.Clamp(tempoScale, 0.1f, 8.0f) : 1.0f;
        double elapsedSec = microTickIndex * (double)FixedDeltaTime * safeScale;

        double lunarPhase = (elapsedSec * (Math.PI * 2.0 / LunarPeriodSeconds)) % (Math.PI * 2.0);
        double solarPhase = (elapsedSec * (Math.PI * 2.0 / SolarPeriodSeconds)) % (Math.PI * 2.0);

        lunarTerm = MathF.Sin((float)lunarPhase);
        solarTerm = MathF.Sin((float)solarPhase);
        wrappedPhaseRad = (float)lunarPhase;

        return (0.68f * lunarTerm) + (0.32f * solarTerm);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeHarmonicResonance(
        float pendulumAngleRad,
        float pendulumAngularVelRadPerSec,
        float naturalFreqRadPerSec,
        float springTension01)
    {
        if (!float.IsFinite(pendulumAngleRad) ||
            !float.IsFinite(pendulumAngularVelRadPerSec) ||
            !float.IsFinite(naturalFreqRadPerSec))
        {
            return 0.0f;
        }

        float safeOmega = MathF.Max(0.5f, naturalFreqRadPerSec);
        float normalizedVel = pendulumAngularVelRadPerSec / safeOmega;
        float amplitude = MathF.Sqrt((pendulumAngleRad * pendulumAngleRad) + (normalizedVel * normalizedVel));
        float safeTension = float.IsFinite(springTension01) ? Math.Clamp(springTension01, 0.0f, 1.0f) : 0.5f;

        // Target harmonic swing envelope is ~0.35 rad; resonance falls off smoothly away from crisp escapement beat
        float amplitudeMatch = MathF.Exp(-MathF.Pow((amplitude - 0.35f) / 0.28f, 2.0f));
        return Math.Clamp(amplitudeMatch * (0.45f + (0.55f * safeTension)), 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeSluiceAperture(
        float predictedTideHeadMeters,
        float measuredFluidHeadMeters,
        float thresholdMeters,
        out SluiceGateState sluiceState)
    {
        if (!float.IsFinite(predictedTideHeadMeters) || !float.IsFinite(measuredFluidHeadMeters))
        {
            sluiceState = SluiceGateState.Closed;
            return 0.0f;
        }

        float safeThreshold = float.IsFinite(thresholdMeters) ? Math.Clamp(thresholdMeters, 0.5f, 8.0f) : 2.0f;
        float effectiveHead = MathF.Max(predictedTideHeadMeters, measuredFluidHeadMeters);

        if (effectiveHead < safeThreshold * 0.60f)
        {
            sluiceState = SluiceGateState.Closed;
            return 0.0f;
        }

        float span = MathF.Max(0.25f, safeThreshold * 0.40f);
        float aperture = Math.Clamp((effectiveHead - (safeThreshold * 0.60f)) / span, 0.0f, 1.0f);
        sluiceState = aperture >= 0.72f ? SluiceGateState.Open : SluiceGateState.Throttled;
        return aperture;
    }

    // ------------------------------------------------------------------------
    // 60 Hz Simulation Step
    // ------------------------------------------------------------------------

    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld,
        CausalFluxBus? fluxBus = null,
        DfPressurizedHydrologyEngine? pressurizedHydrology = null,
        int hydroOffsetX = 0,
        int hydroOffsetY = 0,
        int hydroOffsetZ = 0,
        UnifiedPotentialField? unifiedField = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;

        float tidePotential = ComputeCelestialTidePotential(
            microTickIndex,
            _globalAstralTempoScale,
            out float lunarTerm,
            out float solarTerm,
            out float globalPhaseRad);

        AstralTidePhaseBand globalBand = ClassifyPhaseBand(globalPhaseRad);

        int activeCount = 0;
        int surgeCount = 0;
        int resonantCount = 0;
        int driftCount = 0;
        float sumPredictedHead = 0.0f;
        float sumMeasuredHead = 0.0f;
        float sumResonance = 0.0f;
        float sumDrift = 0.0f;
        float totalCycles = 0.0f;
        int coupledVoxels = 0;

        Span<AstralTideChronometerNode> nodes = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref AstralTideChronometerNode node = ref nodes[i];
            if (node.IsActive == 0) continue;
            activeCount++;

            // 1. Sample VoxelWorld fluid depth, DfPressurizedHydrologyEngine head, UnifiedPotentialField & CausalFluxBus
            float measuredHeadMeters = SampleCavernFluidHead(
                node.Position,
                voxelWorld,
                pressurizedHydrology,
                hydroOffsetX,
                hydroOffsetY,
                hydroOffsetZ,
                unifiedField,
                out int sampled);

            node.CoupledVoxelsSampled = sampled;
            coupledVoxels += sampled;

            float seismicStrain = 0.0f;
            float hydroFluxPressure = 0.0f;
            if (fluxBus != null)
            {
                float sampledPressure = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (float.IsFinite(sampledPressure) && sampledPressure > 0.0f)
                {
                    hydroFluxPressure = Math.Clamp(sampledPressure, 0.0f, 30.0f);
                    measuredHeadMeters += hydroFluxPressure * 0.04f;
                }

                float sampledSeismic = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                if (float.IsFinite(sampledSeismic) && sampledSeismic > 0.0f)
                {
                    seismicStrain = Math.Clamp(sampledSeismic, 0.0f, 25.0f);
                }
            }

            node.MeasuredFluidHeadMeters = Math.Clamp(measuredHeadMeters, 0.0f, 16.0f);

            // 2. Step harmonic pendulum anchor + spring-escapement drift
            float omega0 = ComputePendulumNaturalFrequency(node.PendulumLengthMeters);
            float escapementDrive = (0.14f * node.SpringTension01 * MathF.Sign(node.PendulumAngularVelRadPerSec + 1e-4f)) +
                                    (0.32f * tidePotential);
            float damping = 0.18f;
            float angularAccel = -(omega0 * omega0) * MathF.Sin(node.PendulumAngleRad) -
                                 (damping * node.PendulumAngularVelRadPerSec) +
                                 escapementDrive;

            float prevAngle = node.PendulumAngleRad;
            node.PendulumAngularVelRadPerSec = Math.Clamp(
                node.PendulumAngularVelRadPerSec + (angularAccel * FixedDeltaTime),
                -12.0f,
                12.0f);
            node.PendulumAngleRad = Math.Clamp(
                node.PendulumAngleRad + (node.PendulumAngularVelRadPerSec * FixedDeltaTime),
                -1.25f,
                1.25f);

            // Zero-crossing increments cumulative tide cycles and gently unwinds spring tension
            if ((prevAngle < 0.0f && node.PendulumAngleRad >= 0.0f) ||
                (prevAngle > 0.0f && node.PendulumAngleRad <= 0.0f))
            {
                node.CumulativeTideCycles += 0.5f;
                node.SpringTension01 = Math.Clamp(node.SpringTension01 - 0.0008f, 0.04f, 1.0f);
            }

            // Seismic strain induces escapement drift; strong spring tension counters drift
            float driftDelta = ((seismicStrain * 0.015f) - (0.04f * node.SpringTension01 * node.EscapementDriftSec)) * FixedDeltaTime;
            node.EscapementDriftSec = Math.Clamp(node.EscapementDriftSec + driftDelta, -3.0f, 3.0f);

            // 3. Evaluate resonance, astral phase & predicted cavern flood-tide head
            node.LunarAlignmentFactor = lunarTerm;
            node.SolarAlignmentFactor = solarTerm;
            node.AstralPhaseRad = (globalPhaseRad + (node.EscapementDriftSec * 0.25f)) % MathF.Tau;
            if (node.AstralPhaseRad < 0.0f) node.AstralPhaseRad += MathF.Tau;
            node.PhaseBand = globalBand;

            node.HarmonicResonance01 = ComputeHarmonicResonance(
                node.PendulumAngleRad,
                node.PendulumAngularVelRadPerSec,
                omega0,
                node.SpringTension01);

            float prevPredictedHead = node.PredictedTideHeadMeters;
            float normalizedTide01 = 0.5f + (0.5f * tidePotential);
            float driftBias = MathF.Abs(node.EscapementDriftSec) * 0.30f;
            float rawPredictedHead = (0.35f + (BaseTideAmplitudeMeters * normalizedTide01)) *
                                     (0.85f + (0.25f * node.HarmonicResonance01)) +
                                     (node.MeasuredFluidHeadMeters * 0.25f) +
                                     driftBias;
            node.PredictedTideHeadMeters = Math.Clamp(rawPredictedHead, 0.0f, 12.0f);
            node.TideSurgeRateMetersPerSec = (node.PredictedTideHeadMeters - prevPredictedHead) / FixedDeltaTime;

            // 4. Subterranean sluice timing & conservative fluid-flux coupling
            node.SluiceAperture01 = ComputeSluiceAperture(
                node.PredictedTideHeadMeters,
                node.MeasuredFluidHeadMeters,
                node.SluiceThresholdMeters,
                out SluiceGateState sluiceState);
            node.SluiceState = sluiceState;

            if (unifiedField != null && node.SluiceAperture01 > 0.1f && node.MeasuredFluidHeadMeters > 0.2f)
            {
                int wx = (int)MathF.Floor(node.Position.X);
                int wy = (int)MathF.Floor(node.Position.Y);
                int wz = (int)MathF.Floor(node.Position.Z);
                float reliefFluxKg = node.SluiceAperture01 * 2.5f * FixedDeltaTime;
                unifiedField.AccumulateFluidFlux(wx, wy, wz, reliefFluxKg);
            }

            if (fluxBus != null &&
                (node.PredictedTideHeadMeters >= node.SluiceThresholdMeters ||
                 node.HarmonicResonance01 >= ResonanceThreshold01) &&
                (microTickIndex % 20UL) == 0UL)
            {
                float mag = Math.Clamp(node.PredictedTideHeadMeters * 0.85f, 0.25f, 12.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    node.Position,
                    mag,
                    4.0f,
                    microTickIndex,
                    CausalFluxKind.HydrologyPressure,
                    sourcePillarId: 2));
            }

            // 5. Status classification
            if (MathF.Abs(node.EscapementDriftSec) >= DriftAlertSeconds || node.SpringTension01 < 0.12f)
            {
                node.Status = AstralTideChronometerStatus.EscapementDrift;
                driftCount++;
            }
            else if (node.PredictedTideHeadMeters >= node.SluiceThresholdMeters ||
                     node.MeasuredFluidHeadMeters >= FloodSurgeThresholdMeters)
            {
                node.Status = AstralTideChronometerStatus.FloodSurge;
                surgeCount++;
            }
            else if (node.HarmonicResonance01 >= ResonanceThreshold01)
            {
                node.Status = AstralTideChronometerStatus.HarmonicResonance;
                resonantCount++;
            }
            else if (MathF.Abs(node.TideSurgeRateMetersPerSec) < 0.03f)
            {
                node.Status = AstralTideChronometerStatus.SlackTide;
            }
            else
            {
                node.Status = AstralTideChronometerStatus.EbbPhase;
            }

            sumPredictedHead += node.PredictedTideHeadMeters;
            sumMeasuredHead += node.MeasuredFluidHeadMeters;
            sumResonance += node.HarmonicResonance01;
            sumDrift += MathF.Abs(node.EscapementDriftSec);
            totalCycles += node.CumulativeTideCycles;
        }

        _latestFrame = new AstralTideChronometerSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            FloodSurgeCount = surgeCount,
            HarmonicResonanceCount = resonantCount,
            EscapementDriftCount = driftCount,
            MeanPredictedTideHeadMeters = activeCount > 0 ? sumPredictedHead / activeCount : 0.0f,
            MeanMeasuredFluidHeadMeters = activeCount > 0 ? sumMeasuredHead / activeCount : 0.0f,
            MeanHarmonicResonance01 = activeCount > 0 ? sumResonance / activeCount : 0.0f,
            MeanEscapementDriftSec = activeCount > 0 ? sumDrift / activeCount : 0.0f,
            GlobalAstralPhaseRad = globalPhaseRad,
            TotalTideCycles = totalCycles,
            CoupledVoxelsStepped = coupledVoxels
        };
    }

    public void CaptureSnapshot(AstralTideChronometerSnapshotBuffer targetBuffer)
    {
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount));
    }

    private static AstralTidePhaseBand ClassifyPhaseBand(float phaseRad)
    {
        if (phaseRad < MathF.PI * 0.5f) return AstralTidePhaseBand.RisingFlood;
        if (phaseRad < MathF.PI) return AstralTidePhaseBand.HighSpring;
        if (phaseRad < MathF.PI * 1.5f) return AstralTidePhaseBand.RecedingEbb;
        return AstralTidePhaseBand.LowEbb;
    }

    private static float SampleCavernFluidHead(
        Vector3 position,
        VoxelWorld? voxelWorld,
        DfPressurizedHydrologyEngine? pressurizedHydrology,
        int hydroOffsetX,
        int hydroOffsetY,
        int hydroOffsetZ,
        UnifiedPotentialField? unifiedField,
        out int sampledCount)
    {
        sampledCount = 0;
        float headMeters = 0.0f;

        int cx = (int)MathF.Floor(position.X);
        int cy = (int)MathF.Floor(position.Y);
        int cz = (int)MathF.Floor(position.Z);

        if (voxelWorld != null)
        {
            float fluidColumns = 0.0f;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -2; dy <= 1; dy++)
                    {
                        Voxel v = voxelWorld.GetVoxel(cx + dx, cy + dy, cz + dz);
                        if (v.Material == MaterialId.None) continue;
                        sampledCount++;
                        if (v.IsFluid || v.Material == MaterialId.LiquidWater)
                        {
                            float frac = v.CustomData > 0 ? Math.Clamp(v.CustomData / 255.0f, 0.15f, 1.0f) : 1.0f;
                            fluidColumns += frac;
                        }
                    }
                }
            }

            if (fluidColumns > 0.0f)
            {
                headMeters = MathF.Max(headMeters, fluidColumns / 9.0f * 2.5f);
            }
        }

        if (pressurizedHydrology != null)
        {
            int hx = cx - hydroOffsetX;
            int hy = cy - hydroOffsetY;
            int hz = cz - hydroOffsetZ;
            if (pressurizedHydrology.TryGetCellSample(hx, hy, hz, out DfPressurizedFluidCell cell))
            {
                sampledCount++;
                float depthHead = cell.WaterDepth / 7.0f;
                float pressureHead = MathF.Max(0.0f, cell.PressureHeadKPa) / GravityMs2;
                headMeters = MathF.Max(headMeters, depthHead + pressureHead);
            }
        }

        if (unifiedField != null && unifiedField.TryGetCell(cx, cy, cz, out UnifiedCellState uCell))
        {
            sampledCount++;
            float unifiedHead = MathF.Max(0.0f, uCell.HydrostaticHeadMeters);
            if (float.IsFinite(unifiedHead))
            {
                headMeters = MathF.Max(headMeters, unifiedHead);
            }
        }

        return headMeters;
    }
}
