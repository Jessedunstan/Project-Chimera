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
/// Operational ward state of a <see cref="SylvanAmberResonatorNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum SylvanResonatorStatus : byte
{
    Dormant = 0,
    HumAttuned = 1,
    SapResonating = 2,
    WardCoupled = 3,
    TremorDamping = 4,
    SporePacifying = 5,
    SapDepleted = 6
}

/// <summary>
/// Harmonic tuning fork register carved into an ancient heartwood resonator pillar.
/// </summary>
public enum HeartwoodForkHarmonic : byte
{
    RootBass = 0,
    AmberAlto = 1,
    CanopyTenor = 2,
    SylvanChime = 3
}

/// <summary>
/// Unmanaged root-vein harmonic ward arc linking two coupled <see cref="SylvanAmberResonatorNode"/> pillars.
/// Pure C#, 4-byte packed for zero-GC contiguous snapshot transport.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SylvanAmberRootVeinArc
{
    public uint SourceNodeId;
    public uint TargetNodeId;
    public Vector3 Origin;
    public Vector3 TerminalPoint;
    public float CouplingStrength01;
    public float WardFlux;
    public float ArcLengthMeters;
    public float PhaseOffsetRad;
    public byte IsActive;
    public byte IsSubterraneanBlocked;
    public ushort Reserved;

    /// <summary>True when solid stone attenuates the direct subterranean root-vein arc.</summary>
    public readonly bool HasStoneAttenuation => IsSubterraneanBlocked != 0;
}

/// <summary>
/// Unmanaged sylvan amber resonator &amp; heartwood tuning fork node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="SylvanAmberResonatorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SylvanAmberResonatorNode
{
    public uint NodeId;
    public Vector3 Position;
    public float AmberSapReserve01;
    public float AmberSapDecayRatePerSec;
    public float TuningForkFrequencyHz;
    public float HarmonicAmplitude01;
    public float WardRadiusMeters;
    public float RootVeinCoupling01;
    public float FloraVitalityBoost01;
    public float SporePacificationRateKgPerSec;
    public float TotalSporesPacifiedKg;
    public float LocalSporePressureKg;
    public float AcousticTremorDampedPa;
    public float TotalTremorDampedImpulse;
    public int CoupledNeighborCount;
    public int CoupledVoxelsSampled;
    public SylvanResonatorStatus Status;
    public HeartwoodForkHarmonic HarmonicBand;
    public byte IsActive;
    public byte HasHeartwoodGrounding;

    /// <summary>True when this resonator is actively pacifying subterranean shadow-spores.</summary>
    public readonly bool IsPacifyingSpores => Status == SylvanResonatorStatus.SporePacifying;

    /// <summary>True when this resonator is actively damping cavern seismic or shockwave tremors.</summary>
    public readonly bool IsDampingTremors => Status == SylvanResonatorStatus.TremorDamping;

    /// <summary>True when root-vein ward arcs couple this pillar to at least one neighbor resonator.</summary>
    public readonly bool IsWardCoupled =>
        CoupledNeighborCount > 0 && RootVeinCoupling01 >= SylvanAmberResonatorEngine.CouplingThreshold01;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="SylvanAmberResonatorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SylvanAmberResonatorSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveResonatorCount;
    public int ActiveWardArcCount;
    public int TremorDampingCount;
    public int SporePacifyingCount;
    public int WardCoupledCount;
    public float MeanAmberSapReserve01;
    public float MeanHarmonicAmplitude01;
    public float MeanRootVeinCoupling01;
    public float MeanFloraVitalityBoost01;
    public float TotalSporesPacifiedKg;
    public float TotalTremorDampedImpulse;
    public float GlobalHeartwoodPhaseRad;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class SylvanAmberResonatorSnapshot
{
    public bool Initialized;
    public SylvanAmberResonatorSnapshotFrame Frame;
    public readonly SylvanAmberResonatorNode[] Nodes =
        new SylvanAmberResonatorNode[SylvanAmberResonatorEngine.MaxResonators];
    public readonly SylvanAmberRootVeinArc[] WardArcs =
        new SylvanAmberRootVeinArc[SylvanAmberResonatorEngine.MaxWardArcs];
    public int NodeCount;
    public int WardArcCount;

    public void CopyFrom(
        in SylvanAmberResonatorSnapshotFrame frame,
        ReadOnlySpan<SylvanAmberResonatorNode> sourceNodes,
        ReadOnlySpan<SylvanAmberRootVeinArc> sourceArcs)
    {
        Initialized = true;
        Frame = frame;

        int nCount = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, nCount).CopyTo(Nodes);
        NodeCount = nCount;

        int aCount = Math.Min(sourceArcs.Length, WardArcs.Length);
        sourceArcs.Slice(0, aCount).CopyTo(WardArcs);
        WardArcCount = aCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation sylvan amber resonator engine.
/// Models amber-sap harmonic decay, carved heartwood tuning forks, root-vein ward coupling,
/// subterranean flora vitality nourishment, cavern spore pacification, and acoustic tremor damping
/// coupled to <see cref="VoxelWorld"/>, <see cref="CausalFluxBus"/>, and <see cref="UnifiedPotentialField"/>.
/// </summary>
public sealed class SylvanAmberResonatorEngine
{
    public const int MaxResonators = 16;
    public const int MaxWardArcs = 32;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    public const float HeartwoodCycleSeconds = 24.0f;
    public const float DefaultWardRadiusMeters = 14.0f;
    public const float MinWardRadiusMeters = 4.0f;
    public const float MaxWardRadiusMeters = 28.0f;

    public const float DefaultTuningForkFrequencyHz = 174.0f;
    public const float MinTuningForkFrequencyHz = 88.0f;
    public const float MaxTuningForkFrequencyHz = 528.0f;

    public const float BaseAmberSapDecayPerSec = 0.0045f;
    public const float CouplingThreshold01 = 0.35f;
    public const float SporePacifyRateKgPerSec = 0.38f;
    public const float TremorDampRatePaPerSec = 42.0f;
    public const float FloraVitalityFluxKgPerSec = 0.08f;

    private const int FloraSampleRingCount = 4;

    private readonly SylvanAmberResonatorNode[] _nodes = new SylvanAmberResonatorNode[MaxResonators];
    private readonly SylvanAmberRootVeinArc[] _wardArcs = new SylvanAmberRootVeinArc[MaxWardArcs];
    private int _nodeCount;
    private int _wardArcCount;
    private uint _nextNodeId = 1;
    private float _globalHeartwoodPhaseOffsetRad;
    private SylvanAmberResonatorSnapshotFrame _latestFrame;

    private readonly SylvanAmberResonatorSnapshot _backBufferA = new();
    private readonly SylvanAmberResonatorSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<SylvanAmberResonatorSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public SylvanAmberResonatorEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<SylvanAmberResonatorSnapshot>(_backBufferA);
    }

    public int NodeCount => _nodeCount;
    public int WardArcCount => _wardArcCount;
    public float GlobalHeartwoodPhaseOffsetRad => _globalHeartwoodPhaseOffsetRad;
    public ref readonly SylvanAmberResonatorSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<SylvanAmberResonatorNode> Nodes => _nodes.AsSpan(0, _nodeCount);
    public ReadOnlySpan<SylvanAmberRootVeinArc> WardArcs => _wardArcs.AsSpan(0, _wardArcCount);
    public DoubleBufferedSnapshot<SylvanAmberResonatorSnapshot> SnapshotBuffer => _snapshotBuffer;

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        Array.Clear(_wardArcs, 0, _wardArcs.Length);
        _nodeCount = 0;
        _wardArcCount = 0;
        _nextNodeId = 1;
        _globalHeartwoodPhaseOffsetRad = 0.0f;
        _latestFrame = default;

        _backBufferA.CopyFrom(in _latestFrame, ReadOnlySpan<SylvanAmberResonatorNode>.Empty, ReadOnlySpan<SylvanAmberRootVeinArc>.Empty);
        _backBufferB.CopyFrom(in _latestFrame, ReadOnlySpan<SylvanAmberResonatorNode>.Empty, ReadOnlySpan<SylvanAmberRootVeinArc>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public void SetPhaseOffset(float offsetRad)
    {
        if (!float.IsFinite(offsetRad)) return;
        float wrapped = offsetRad % MathF.Tau;
        if (wrapped < 0.0f) wrapped += MathF.Tau;
        _globalHeartwoodPhaseOffsetRad = wrapped;
    }

    public uint RegisterResonator(
        Vector3 position,
        float initialSapReserve01 = 0.92f,
        float tuningForkFrequencyHz = DefaultTuningForkFrequencyHz,
        float wardRadiusMeters = DefaultWardRadiusMeters,
        HeartwoodForkHarmonic harmonicBand = HeartwoodForkHarmonic.AmberAlto)
    {
        if (_nodeCount >= MaxResonators) return 0;
        if (!IsFiniteVector(position)) return 0;

        float safeSap = float.IsFinite(initialSapReserve01)
            ? Math.Clamp(initialSapReserve01, 0.0f, 1.0f)
            : 0.92f;
        float safeFreq = float.IsFinite(tuningForkFrequencyHz)
            ? Math.Clamp(tuningForkFrequencyHz, MinTuningForkFrequencyHz, MaxTuningForkFrequencyHz)
            : DefaultTuningForkFrequencyHz;
        float safeRadius = float.IsFinite(wardRadiusMeters)
            ? Math.Clamp(wardRadiusMeters, MinWardRadiusMeters, MaxWardRadiusMeters)
            : DefaultWardRadiusMeters;

        uint id = _nextNodeId++;
        ref SylvanAmberResonatorNode node = ref _nodes[_nodeCount];
        node = new SylvanAmberResonatorNode
        {
            NodeId = id,
            Position = position,
            AmberSapReserve01 = safeSap,
            AmberSapDecayRatePerSec = BaseAmberSapDecayPerSec,
            TuningForkFrequencyHz = safeFreq,
            HarmonicAmplitude01 = safeSap * 0.72f,
            WardRadiusMeters = safeRadius,
            RootVeinCoupling01 = 0.0f,
            FloraVitalityBoost01 = 0.0f,
            SporePacificationRateKgPerSec = 0.0f,
            TotalSporesPacifiedKg = 0.0f,
            LocalSporePressureKg = 0.0f,
            AcousticTremorDampedPa = 0.0f,
            TotalTremorDampedImpulse = 0.0f,
            CoupledNeighborCount = 0,
            CoupledVoxelsSampled = 0,
            Status = safeSap > 0.05f ? SylvanResonatorStatus.HumAttuned : SylvanResonatorStatus.SapDepleted,
            HarmonicBand = harmonicBand,
            IsActive = 1,
            HasHeartwoodGrounding = 1
        };

        _nodeCount++;
        return id;
    }

    public bool TryTuneFork(
        uint nodeId,
        float tuningForkFrequencyHz,
        HeartwoodForkHarmonic? harmonicBand = null)
    {
        if (!float.IsFinite(tuningForkFrequencyHz)) return false;
        int idx = FindResonatorIndex(nodeId);
        if (idx < 0) return false;

        _nodes[idx].TuningForkFrequencyHz = Math.Clamp(
            tuningForkFrequencyHz,
            MinTuningForkFrequencyHz,
            MaxTuningForkFrequencyHz);

        if (harmonicBand.HasValue)
        {
            _nodes[idx].HarmonicBand = harmonicBand.Value;
        }
        else
        {
            _nodes[idx].HarmonicBand = ClassifyHarmonicBand(_nodes[idx].TuningForkFrequencyHz);
        }

        return true;
    }

    public bool TryInfuseAmberSap(uint nodeId, float sapDelta01 = 0.45f)
    {
        if (!float.IsFinite(sapDelta01)) return false;
        int idx = FindResonatorIndex(nodeId);
        if (idx < 0) return false;

        _nodes[idx].AmberSapReserve01 = Math.Clamp(
            _nodes[idx].AmberSapReserve01 + MathF.Abs(sapDelta01),
            0.0f,
            1.0f);
        return true;
    }

    public bool TryStrikeTuningFork(uint nodeId, float harmonicBoost01 = 0.40f)
    {
        if (!float.IsFinite(harmonicBoost01)) return false;
        int idx = FindResonatorIndex(nodeId);
        if (idx < 0) return false;

        ref SylvanAmberResonatorNode node = ref _nodes[idx];
        if (node.AmberSapReserve01 <= 0.02f) return false;

        node.HarmonicAmplitude01 = Math.Clamp(
            node.HarmonicAmplitude01 + MathF.Abs(harmonicBoost01),
            0.0f,
            1.0f);
        return true;
    }

    public bool TryGetResonator(uint nodeId, out SylvanAmberResonatorNode node)
    {
        int idx = FindResonatorIndex(nodeId);
        if (idx < 0)
        {
            node = default;
            return false;
        }
        node = _nodes[idx];
        return true;
    }

    private int FindResonatorIndex(uint nodeId)
    {
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].NodeId == nodeId) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Analytical Heartwood Harmonics, Sap Decay & Root-Vein Consonance
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static HeartwoodForkHarmonic ClassifyHarmonicBand(float frequencyHz)
    {
        if (frequencyHz < 140.0f) return HeartwoodForkHarmonic.RootBass;
        if (frequencyHz < 240.0f) return HeartwoodForkHarmonic.AmberAlto;
        if (frequencyHz < 360.0f) return HeartwoodForkHarmonic.CanopyTenor;
        return HeartwoodForkHarmonic.SylvanChime;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeHeartwoodPhase(ulong microTickIndex, float phaseOffsetRad)
    {
        double elapsedSec = microTickIndex * (double)FixedDeltaTime;
        double raw = (elapsedSec * (Math.PI * 2.0 / HeartwoodCycleSeconds)) + phaseOffsetRad;
        double wrapped = raw % (Math.PI * 2.0);
        if (wrapped < 0.0) wrapped += Math.PI * 2.0;
        return (float)wrapped;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeHarmonicConsonance(float freqA, float freqB)
    {
        if (!float.IsFinite(freqA) || !float.IsFinite(freqB) || freqA <= 1.0f || freqB <= 1.0f)
        {
            return 0.0f;
        }

        float ratio = freqA >= freqB ? freqA / freqB : freqB / freqA;
        // Octave fold into [1.0, 2.0)
        while (ratio >= 2.0f) ratio *= 0.5f;

        // Consonance peaks near unison (1.0), fourth (1.333), and fifth (1.500)
        float dUnison = MathF.Abs(ratio - 1.0f);
        float dFourth = MathF.Abs(ratio - 1.3333f);
        float dFifth = MathF.Abs(ratio - 1.5f);
        float dOctave = MathF.Abs(ratio - 2.0f);
        float bestDist = MathF.Min(MathF.Min(dUnison, dOctave), MathF.Min(dFourth, dFifth));
        return Math.Clamp(MathF.Exp(-(bestDist * bestDist) / (0.18f * 0.18f)), 0.15f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCategoryGroundingFactor(MaterialCategory category)
    {
        return category switch
        {
            MaterialCategory.Organic => 1.15f,
            MaterialCategory.Soil => 1.08f,
            MaterialCategory.SedimentaryRock => 0.96f,
            MaterialCategory.MetamorphicRock => 0.94f,
            MaterialCategory.IgneousIntrusiveRock => 0.90f,
            MaterialCategory.IgneousExtrusiveRock => 0.88f,
            MaterialCategory.Ore => 0.92f,
            MaterialCategory.Gem => 1.04f,
            _ => 0.65f
        };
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

        float globalPhaseRad = ComputeHeartwoodPhase(microTickIndex, _globalHeartwoodPhaseOffsetRad);
        Span<SylvanAmberResonatorNode> nodes = _nodes.AsSpan(0, _nodeCount);

        // Pass 1: Grounding check, sap decay, and clear coupling accumulators
        for (int i = 0; i < nodes.Length; i++)
        {
            ref SylvanAmberResonatorNode node = ref nodes[i];
            if (node.IsActive == 0) continue;

            node.CoupledNeighborCount = 0;
            node.RootVeinCoupling01 = 0.0f;
            node.CoupledVoxelsSampled = 0;

            float groundingFactor = 0.92f;
            bool grounded = true;
            if (voxelWorld != null)
            {
                int gx = (int)MathF.Floor(node.Position.X);
                int gy = (int)MathF.Floor(node.Position.Y - 0.65f);
                int gz = (int)MathF.Floor(node.Position.Z);
                Voxel baseVoxel = voxelWorld.GetVoxel(gx, gy, gz);
                node.CoupledVoxelsSampled++;

                if (baseVoxel.IsSolid)
                {
                    MaterialCategory cat = MaterialRegistry.GetCategory(baseVoxel.Material);
                    groundingFactor = ComputeCategoryGroundingFactor(cat);
                    grounded = true;
                }
                else
                {
                    groundingFactor = 0.62f;
                    grounded = false;
                }
            }
            node.HasHeartwoodGrounding = grounded ? (byte)1 : (byte)0;

            // Gentle root moisture/nutrient trickle slows amber-sap depletion in living soil
            float soilReplenishPerSec = 0.0f;
            if (unifiedField != null)
            {
                int cx = (int)MathF.Floor(node.Position.X);
                int cy = (int)MathF.Floor(node.Position.Y);
                int cz = (int)MathF.Floor(node.Position.Z);
                if (unifiedField.TryGetCell(cx, cy - 1, cz, out UnifiedCellState rootCell))
                {
                    node.CoupledVoxelsSampled++;
                    float moisture = float.IsFinite(rootCell.SubstrateMoisture01)
                        ? Math.Clamp(rootCell.SubstrateMoisture01, 0.0f, 1.0f)
                        : 0.0f;
                    soilReplenishPerSec = moisture * 0.0018f;
                }
            }

            float loadFactor = 0.45f + (0.55f * Math.Clamp(node.HarmonicAmplitude01, 0.0f, 1.0f));
            float decayRatePerSec = (BaseAmberSapDecayPerSec * loadFactor) / MathF.Max(0.5f, groundingFactor);
            float netDecayPerSec = MathF.Max(0.0f, decayRatePerSec - soilReplenishPerSec);
            node.AmberSapDecayRatePerSec = netDecayPerSec;
            node.AmberSapReserve01 = Math.Clamp(
                node.AmberSapReserve01 - (netDecayPerSec * FixedDeltaTime),
                0.0f,
                1.0f);
        }

        // Pass 2: Root-Vein Ward Coupling across active resonator pairs
        _wardArcCount = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            ref SylvanAmberResonatorNode a = ref nodes[i];
            if (a.IsActive == 0 || a.AmberSapReserve01 <= 0.02f) continue;

            for (int j = i + 1; j < nodes.Length; j++)
            {
                ref SylvanAmberResonatorNode b = ref nodes[j];
                if (b.IsActive == 0 || b.AmberSapReserve01 <= 0.02f) continue;

                float maxPairRange = MathF.Max(a.WardRadiusMeters, b.WardRadiusMeters) * 1.35f;
                float distSq = Vector3.DistanceSquared(a.Position, b.Position);
                if (distSq > maxPairRange * maxPairRange || distSq < 0.04f) continue;

                float dist = MathF.Sqrt(distSq);
                float proximity01 = Math.Clamp(1.0f - (dist / (maxPairRange * 1.15f)), 0.12f, 1.0f);
                float consonance01 = ComputeHarmonicConsonance(a.TuningForkFrequencyHz, b.TuningForkFrequencyHz);
                float sapMean01 = 0.5f * (a.AmberSapReserve01 + b.AmberSapReserve01);

                byte stoneBlocked = 0;
                float terrainTransmissivity = 1.0f;
                if (voxelWorld != null)
                {
                    Vector3 arcStart = a.Position + new Vector3(0.0f, 0.35f, 0.0f);
                    Vector3 arcEnd = b.Position + new Vector3(0.0f, 0.35f, 0.0f);
                    Vector3 arcDir = Vector3.Normalize(arcEnd - arcStart);
                    if (VoxelRaycast.Cast(voxelWorld, arcStart, arcDir, dist, out VoxelRaycastHit hit, hitFluids: false))
                    {
                        if (!hit.Voxel.IsTransparent)
                        {
                            stoneBlocked = 1;
                            terrainTransmissivity = 0.62f;
                        }
                    }
                    a.CoupledVoxelsSampled++;
                    b.CoupledVoxelsSampled++;
                }

                float coupling01 = Math.Clamp(proximity01 * consonance01 * sapMean01 * terrainTransmissivity * 1.18f, 0.0f, 1.0f);
                if (coupling01 <= 0.08f) continue;

                a.CoupledNeighborCount++;
                b.CoupledNeighborCount++;
                a.RootVeinCoupling01 = Math.Clamp(a.RootVeinCoupling01 + (coupling01 * 0.65f), 0.0f, 1.0f);
                b.RootVeinCoupling01 = Math.Clamp(b.RootVeinCoupling01 + (coupling01 * 0.65f), 0.0f, 1.0f);

                if (_wardArcCount < MaxWardArcs)
                {
                    ref SylvanAmberRootVeinArc arc = ref _wardArcs[_wardArcCount++];
                    arc = new SylvanAmberRootVeinArc
                    {
                        SourceNodeId = a.NodeId,
                        TargetNodeId = b.NodeId,
                        Origin = a.Position + new Vector3(0.0f, 0.25f, 0.0f),
                        TerminalPoint = b.Position + new Vector3(0.0f, 0.25f, 0.0f),
                        CouplingStrength01 = coupling01,
                        WardFlux = coupling01 * (a.HarmonicAmplitude01 + b.HarmonicAmplitude01) * 8.0f,
                        ArcLengthMeters = dist,
                        PhaseOffsetRad = ((a.NodeId + b.NodeId) * 0.6180339f) % MathF.Tau,
                        IsActive = 1,
                        IsSubterraneanBlocked = stoneBlocked,
                        Reserved = 0
                    };
                }
            }
        }

        // Pass 3: Heartwood tuning fork resonance, flora vitality, spore pacification, acoustic tremor damping
        int activeCount = 0;
        int tremorDampingCount = 0;
        int sporePacifyingCount = 0;
        int wardCoupledCount = 0;
        float sumSap = 0.0f;
        float sumAmp = 0.0f;
        float sumCoupling = 0.0f;
        float sumFlora = 0.0f;
        float totalSporesPacified = 0.0f;
        float totalTremorImpulse = 0.0f;
        int totalVoxelsStepped = 0;

        for (int i = 0; i < nodes.Length; i++)
        {
            ref SylvanAmberResonatorNode node = ref nodes[i];
            if (node.IsActive == 0) continue;
            activeCount++;

            // 3a. Heartwood tuning fork harmonic amplitude
            float forkBandWave = 0.82f + (0.18f * MathF.Sin(globalPhaseRad + (node.TuningForkFrequencyHz * 0.025f)));
            float couplingBoost = 1.0f + (node.RootVeinCoupling01 * 0.35f);
            float groundMod = node.HasHeartwoodGrounding != 0 ? 1.0f : 0.72f;
            float targetAmp = node.AmberSapReserve01 > 0.02f
                ? Math.Clamp(node.AmberSapReserve01 * forkBandWave * couplingBoost * groundMod, 0.05f, 1.0f)
                : 0.0f;
            node.HarmonicAmplitude01 = Math.Clamp(
                node.HarmonicAmplitude01 + ((targetAmp - node.HarmonicAmplitude01) * 0.14f),
                0.0f,
                1.0f);

            // 3b. Sample external seismic / shockwave / somatic flux from CausalFluxBus
            float seismicFlux = 0.0f;
            float shockFlux = 0.0f;
            if (fluxBus != null)
            {
                float s = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                if (float.IsFinite(s) && s > 0.0f) seismicFlux = s;

                float k = fluxBus.Sample(node.Position, CausalFluxKind.KineticShockwave, microTickIndex);
                if (float.IsFinite(k) && k > 0.0f) shockFlux = k;
            }

            // 3c. Subterranean flora vitality boost, cavern spore pacification, and acoustic tremor damping in UnifiedPotentialField
            float floraBoost01 = Math.Clamp(
                node.HarmonicAmplitude01 * (0.55f + (0.45f * node.RootVeinCoupling01)),
                0.0f,
                1.0f);
            node.FloraVitalityBoost01 = floraBoost01;

            float sporesPacifiedStepKg = 0.0f;
            float observedSporePressure = 0.0f;
            float tremorDampedPa = 0.0f;

            if (unifiedField != null && node.HarmonicAmplitude01 > 0.04f)
            {
                int baseX = (int)MathF.Floor(node.Position.X);
                int baseY = (int)MathF.Floor(node.Position.Y);
                int baseZ = (int)MathF.Floor(node.Position.Z);

                int ringRadius = Math.Clamp((int)MathF.Round(node.WardRadiusMeters * 0.35f), 2, 6);
                uint phaseMix = (uint)(microTickIndex + (ulong)(node.NodeId * 17U));

                for (int s = 0; s < FloraSampleRingCount; s++)
                {
                    int angleSlot = (int)((phaseMix + (uint)(s * 3)) & 7U);
                    GetDeterministicRingOffset(angleSlot, ringRadius, out int ox, out int oz);
                    int wx = baseX + ox;
                    int wy = baseY - (s & 1);
                    int wz = baseZ + oz;

                    if (unifiedField.TryGetCell(wx, wy, wz, out UnifiedCellState cell))
                    {
                        node.CoupledVoxelsSampled++;

                        // Flora vitality nourishment in moist subterranean soil
                        float moisture = float.IsFinite(cell.SubstrateMoisture01)
                            ? Math.Clamp(cell.SubstrateMoisture01, 0.0f, 1.0f)
                            : 0.0f;
                        if (moisture > 0.05f && floraBoost01 > 0.10f)
                        {
                            float trophicBoost = FloraVitalityFluxKgPerSec * floraBoost01 * moisture * FixedDeltaTime;
                            unifiedField.AccumulateTrophicFlux(wx, wy, wz, trophicBoost);
                        }

                        // Cavern spore pacification: neutralize excess mycelial / shadow-spore flux
                        float mycelial = float.IsFinite(cell.MycelialCharge01)
                            ? Math.Clamp(cell.MycelialCharge01, 0.0f, 1.0f)
                            : 0.0f;
                        float carbon = float.IsFinite(cell.NutrientCarbonMassKg)
                            ? MathF.Max(0.0f, cell.NutrientCarbonMassKg)
                            : 0.0f;
                        float pendingTrophic = float.IsFinite(cell.AccumulatedTrophicFluxKg)
                            ? cell.AccumulatedTrophicFluxKg
                            : 0.0f;

                        if (mycelial > 0.25f)
                        {
                            float sporePool = MathF.Max(0.0f, carbon + pendingTrophic) + (mycelial * 0.35f);
                            observedSporePressure += sporePool;
                            float pacifyCap = SporePacifyRateKgPerSec * node.HarmonicAmplitude01 * FixedDeltaTime;
                            float pacified = MathF.Min(sporePool * 0.25f, pacifyCap);
                            if (pacified > 1e-6f)
                            {
                                unifiedField.AccumulateTrophicFlux(wx, wy, wz, -pacified);
                                sporesPacifiedStepKg += pacified;
                            }
                        }

                        // Acoustic tremor damping: counter-phase stress & seismic wave dissipation
                        float cellStress = float.IsFinite(cell.ElasticStressPa) ? MathF.Abs(cell.ElasticStressPa) : 0.0f;
                        float cellWave = float.IsFinite(cell.SeismicWaveVelocity) ? MathF.Abs(cell.SeismicWaveVelocity) : 0.0f;
                        if (cellStress > 1.0f || cellWave > 0.01f)
                        {
                            float dampCap = TremorDampRatePaPerSec * node.HarmonicAmplitude01 * FixedDeltaTime;
                            float damped = MathF.Min(cellStress * 0.35f + (cellWave * 10.0f), dampCap);
                            if (damped > 1e-5f)
                            {
                                unifiedField.AccumulateStressImpulse(wx, wy, wz, -damped);
                                tremorDampedPa += damped;
                            }
                        }
                    }

                    // Also boost active subterranean flora / crop slots if present
                    if (unifiedField.TryGetCropSlot(wx, wy, wz, out SparseCropSlot crop) && floraBoost01 > 0.10f)
                    {
                        node.CoupledVoxelsSampled++;
                        crop.GrowthProgress01 = Math.Clamp(
                            crop.GrowthProgress01 + (0.045f * floraBoost01 * FixedDeltaTime),
                            0.0f,
                            1.0f);
                        crop.Moisture01 = Math.Clamp(
                            crop.Moisture01 + (0.025f * floraBoost01 * FixedDeltaTime),
                            0.0f,
                            1.0f);
                        crop.MycelialCharge01 = Math.Clamp(
                            crop.MycelialCharge01 - (0.06f * node.HarmonicAmplitude01 * FixedDeltaTime),
                            0.0f,
                            1.0f);
                        unifiedField.SetCropSlot(wx, wy, wz, in crop);
                    }
                }

                // Crustal 2D seismic shear & wave velocity damping directly beneath resonator
                if (unifiedField.TryGetCrustalCell(baseX, baseZ, out CrustalProjectionCell crustal))
                {
                    node.CoupledVoxelsSampled++;
                    float shear = float.IsFinite(crustal.ShearStressPa) ? crustal.ShearStressPa : 0.0f;
                    float waveVel = float.IsFinite(crustal.WaveVelocity) ? crustal.WaveVelocity : 0.0f;
                    if (MathF.Abs(shear) > 0.5f || MathF.Abs(waveVel) > 0.005f)
                    {
                        float dampRatio = Math.Clamp(0.35f * node.HarmonicAmplitude01 * FixedDeltaTime * 8.0f, 0.0f, 0.35f);
                        float dShear = -shear * dampRatio;
                        float dWave = -waveVel * dampRatio;
                        unifiedField.AddCrustalImpulse(baseX, baseZ, dShear, dWave);
                        tremorDampedPa += MathF.Abs(dShear) + (MathF.Abs(dWave) * 12.0f);
                    }
                }
            }

            // Counter-phase damping of CausalFluxBus seismic/shockwave energy
            float externalTremor = seismicFlux + shockFlux;
            if (externalTremor > 0.05f && node.HarmonicAmplitude01 > 0.05f)
            {
                float busDamped = MathF.Min(
                    externalTremor * 0.45f,
                    TremorDampRatePaPerSec * node.HarmonicAmplitude01 * FixedDeltaTime);
                tremorDampedPa += busDamped;
            }

            node.LocalSporePressureKg = observedSporePressure;
            node.SporePacificationRateKgPerSec = sporesPacifiedStepKg / FixedDeltaTime;
            node.TotalSporesPacifiedKg += sporesPacifiedStepKg;
            node.AcousticTremorDampedPa = tremorDampedPa;
            node.TotalTremorDampedImpulse += tremorDampedPa;

            // Emit soothing sylvan bio-somatic resonance into CausalFluxBus
            if (fluxBus != null &&
                node.HarmonicAmplitude01 > 0.25f &&
                (microTickIndex % 20UL) == 0UL)
            {
                float wardFlux = Math.Clamp(
                    node.HarmonicAmplitude01 * (1.2f + node.RootVeinCoupling01) * 2.4f,
                    0.2f,
                    8.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    node.Position,
                    wardFlux,
                    node.WardRadiusMeters,
                    microTickIndex,
                    CausalFluxKind.BioElectricSomatic,
                    sourcePillarId: 7));
            }

            // 3d. Classify operational status
            if (node.AmberSapReserve01 <= 0.02f)
            {
                node.Status = SylvanResonatorStatus.SapDepleted;
            }
            else if (tremorDampedPa > 0.05f || externalTremor > 0.35f)
            {
                node.Status = SylvanResonatorStatus.TremorDamping;
                tremorDampingCount++;
            }
            else if (sporesPacifiedStepKg > 1e-5f || observedSporePressure > 0.08f)
            {
                node.Status = SylvanResonatorStatus.SporePacifying;
                sporePacifyingCount++;
            }
            else if (node.IsWardCoupled)
            {
                node.Status = SylvanResonatorStatus.WardCoupled;
                wardCoupledCount++;
            }
            else if (node.HarmonicAmplitude01 >= 0.45f)
            {
                node.Status = SylvanResonatorStatus.SapResonating;
            }
            else if (node.HarmonicAmplitude01 >= 0.12f)
            {
                node.Status = SylvanResonatorStatus.HumAttuned;
            }
            else
            {
                node.Status = SylvanResonatorStatus.Dormant;
            }

            sumSap += node.AmberSapReserve01;
            sumAmp += node.HarmonicAmplitude01;
            sumCoupling += node.RootVeinCoupling01;
            sumFlora += node.FloraVitalityBoost01;
            totalSporesPacified += node.TotalSporesPacifiedKg;
            totalTremorImpulse += node.TotalTremorDampedImpulse;
            totalVoxelsStepped += node.CoupledVoxelsSampled;
        }

        _latestFrame = new SylvanAmberResonatorSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveResonatorCount = activeCount,
            ActiveWardArcCount = _wardArcCount,
            TremorDampingCount = tremorDampingCount,
            SporePacifyingCount = sporePacifyingCount,
            WardCoupledCount = wardCoupledCount,
            MeanAmberSapReserve01 = activeCount > 0 ? sumSap / activeCount : 0.0f,
            MeanHarmonicAmplitude01 = activeCount > 0 ? sumAmp / activeCount : 0.0f,
            MeanRootVeinCoupling01 = activeCount > 0 ? sumCoupling / activeCount : 0.0f,
            MeanFloraVitalityBoost01 = activeCount > 0 ? sumFlora / activeCount : 0.0f,
            TotalSporesPacifiedKg = totalSporesPacified,
            TotalTremorDampedImpulse = totalTremorImpulse,
            GlobalHeartwoodPhaseRad = globalPhaseRad,
            CoupledVoxelsStepped = totalVoxelsStepped
        };

        SylvanAmberResonatorSnapshot target = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        target.CopyFrom(
            in _latestFrame,
            _nodes.AsSpan(0, _nodeCount),
            _wardArcs.AsSpan(0, _wardArcCount));
        _snapshotBuffer.Publish(target);
    }

    public void CaptureSnapshot(SylvanAmberResonatorSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _nodes.AsSpan(0, _nodeCount),
            _wardArcs.AsSpan(0, _wardArcCount));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetDeterministicRingOffset(int slot, int radius, out int ox, out int oz)
    {
        switch (slot & 7)
        {
            case 0: ox = radius; oz = 0; break;
            case 1: ox = radius; oz = radius; break;
            case 2: ox = 0; oz = radius; break;
            case 3: ox = -radius; oz = radius; break;
            case 4: ox = -radius; oz = 0; break;
            case 5: ox = -radius; oz = -radius; break;
            case 6: ox = 0; oz = -radius; break;
            default: ox = radius; oz = -radius; break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
