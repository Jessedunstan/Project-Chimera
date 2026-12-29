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
/// Unmanaged state for a single singing quartz resonator node.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="SingingQuartzResonatorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SingingQuartzResonatorNode : IEquatable<SingingQuartzResonatorNode>
{
    public uint ResonatorId;
    public Vector3 Position;
    public float NaturalFrequencyHz;
    public float QualityFactorQ;
    public float PiezoCouplingCoeff;
    public float LatticeDisplacementM;
    public float LatticeVelocityMps;
    public float MechanicalStrain;
    public float MechanicalStressPa;
    public float OutputVoltageV;
    public float StoredChargeUc;
    public float StoredEnergyJ;
    public float SeismicCoupling01;
    public float ResonanceMatch01;
    public int NearbyCrystalVoxelCount;
    public bool IsActive;

    public readonly bool Equals(SingingQuartzResonatorNode other) =>
        ResonatorId == other.ResonatorId &&
        Position.Equals(other.Position) &&
        NaturalFrequencyHz.Equals(other.NaturalFrequencyHz) &&
        QualityFactorQ.Equals(other.QualityFactorQ) &&
        PiezoCouplingCoeff.Equals(other.PiezoCouplingCoeff) &&
        LatticeDisplacementM.Equals(other.LatticeDisplacementM) &&
        LatticeVelocityMps.Equals(other.LatticeVelocityMps) &&
        MechanicalStrain.Equals(other.MechanicalStrain) &&
        MechanicalStressPa.Equals(other.MechanicalStressPa) &&
        OutputVoltageV.Equals(other.OutputVoltageV) &&
        StoredChargeUc.Equals(other.StoredChargeUc) &&
        StoredEnergyJ.Equals(other.StoredEnergyJ) &&
        SeismicCoupling01.Equals(other.SeismicCoupling01) &&
        ResonanceMatch01.Equals(other.ResonanceMatch01) &&
        NearbyCrystalVoxelCount == other.NearbyCrystalVoxelCount &&
        IsActive == other.IsActive;

    public override readonly bool Equals(object? obj) => obj is SingingQuartzResonatorNode other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ResonatorId);
        hash.Add(Position);
        hash.Add(NaturalFrequencyHz);
        hash.Add(QualityFactorQ);
        hash.Add(PiezoCouplingCoeff);
        hash.Add(OutputVoltageV);
        hash.Add(StoredEnergyJ);
        hash.Add(NearbyCrystalVoxelCount);
        hash.Add(IsActive);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="SingingQuartzResonatorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SingingQuartzResonatorSnapshotFrame : IEquatable<SingingQuartzResonatorSnapshotFrame>
{
    public ulong MicroTickIndex;
    public int ActiveResonatorCount;
    public float TotalOutputVoltageV;
    public float PeakOutputVoltageV;
    public float TotalStoredEnergyJ;
    public float MeanQualityFactorQ;
    public float PeakMechanicalStressPa;
    public float MeanResonanceMatch01;
    public int CoupledVoxelsSampled;

    public readonly bool Equals(SingingQuartzResonatorSnapshotFrame other) =>
        MicroTickIndex == other.MicroTickIndex &&
        ActiveResonatorCount == other.ActiveResonatorCount &&
        TotalOutputVoltageV.Equals(other.TotalOutputVoltageV) &&
        PeakOutputVoltageV.Equals(other.PeakOutputVoltageV) &&
        TotalStoredEnergyJ.Equals(other.TotalStoredEnergyJ) &&
        MeanQualityFactorQ.Equals(other.MeanQualityFactorQ) &&
        PeakMechanicalStressPa.Equals(other.PeakMechanicalStressPa) &&
        MeanResonanceMatch01.Equals(other.MeanResonanceMatch01) &&
        CoupledVoxelsSampled == other.CoupledVoxelsSampled;

    public override readonly bool Equals(object? obj) => obj is SingingQuartzResonatorSnapshotFrame other && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(
            MicroTickIndex,
            ActiveResonatorCount,
            TotalOutputVoltageV,
            PeakOutputVoltageV,
            TotalStoredEnergyJ,
            MeanQualityFactorQ,
            PeakMechanicalStressPa,
            CoupledVoxelsSampled);
}

/// <summary>
/// Reference-typed double-buffered snapshot packet published by <see cref="SingingQuartzResonatorEngine"/>
/// for lock-free Godot presentation consumption with 0-byte steady-state GC.
/// </summary>
public sealed class SingingQuartzResonatorSnapshotBuffer
{
    public SingingQuartzResonatorSnapshotFrame Summary;
    public readonly SingingQuartzResonatorNode[] Nodes = new SingingQuartzResonatorNode[SingingQuartzResonatorEngine.MaxResonators];
    public int NodeCount;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic singing quartz resonator engine.
/// Models crystal stress-to-charge resonance via a sub-stepped
/// damped driven harmonic oscillator with quality-factor (<c>Q</c>) damping, resonant
/// pitch matching, stored charge retention, <see cref="IVoxelVolume"/>
/// quartz/crystal/stone/ore strata coupling, and <see cref="EarthPulseLoomEngine"/> crustal
/// wave/stress excitation.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class SingingQuartzResonatorEngine
{
    public const int MaxResonators = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const float DefaultNaturalFrequencyHz = 6.0f;
    public const float MinNaturalFrequencyHz = 1.0f;
    public const float MaxNaturalFrequencyHz = 24.0f;

    // Physical quartz/crystal parameters (alpha-quartz SI constants, zero arbitrary magic numbers)
    public const float QuartzDensityKgM3 = 2650.0f;
    public const float QuartzBaselineD11PcPerN = 2.31f;
    public const float BaselineQualityFactorQ = 18.0f;
    public const float MaxQualityFactorQ = 140.0f;
    public const float EffectiveCrystalLengthM = 0.85f;
    public const float EffectiveCrystalAreaM2 = 0.04f;
    public const float CrystalStackPlateCount = 250.0f;
    public const float CrystalElementCapacitanceFarads = 45.0e-9f;   // 45 nF stack capacitance
    public const float StorageBankCapacitanceFarads = 250.0e-6f;    // 250 uF storage capacitor bank
    public const float RectifierDiodeDropV = 0.7f;
    public const float MaxOutputVoltageV = 5000.0f;
    public const float MaxLatticeDisplacementM = 0.25f;
    public const float MaxLatticeVelocityMps = 25.0f;
    private const int SampleRadiusVoxels = 2;
    private const int OscillatorSubSteps = 4;

    private readonly ContiguousBuffer<SingingQuartzResonatorNode> _resonators;
    private readonly float[] _pendingStressImpulsePa;
    private readonly float[] _capacitorVoltageV;
    private readonly ulong[] _nextFluxEmitTick;
    private readonly SingingQuartzResonatorSnapshotBuffer[] _snapshotBuffers;
    private readonly DoubleBufferedSnapshot<SingingQuartzResonatorSnapshotBuffer> _snapshotBuffer;
    private CausalFluxBus? _fluxBus;
    private int _snapshotBufferIdx;
    private uint _nextResonatorId;
    private SingingQuartzResonatorSnapshotFrame _latestSnapshot;

    public SingingQuartzResonatorEngine()
    {
        _resonators = new ContiguousBuffer<SingingQuartzResonatorNode>(MaxResonators);
        _pendingStressImpulsePa = new float[MaxResonators];
        _capacitorVoltageV = new float[MaxResonators];
        _nextFluxEmitTick = new ulong[MaxResonators];
        _snapshotBuffers = new[]
        {
            new SingingQuartzResonatorSnapshotBuffer(),
            new SingingQuartzResonatorSnapshotBuffer()
        };
        _snapshotBuffer = new DoubleBufferedSnapshot<SingingQuartzResonatorSnapshotBuffer>(_snapshotBuffers[0]);
        _nextResonatorId = 1u;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for cross-pillar seismic/bio-electric coupling.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? bus) => _fluxBus = bus;

    public int ResonatorCount => _resonators.Count;
    public SingingQuartzResonatorSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<SingingQuartzResonatorSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<SingingQuartzResonatorNode> Nodes => _resonators.AsReadOnlySpan();

    /// <summary>
    /// Registers a piezoelectric crystal resonator spire at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>ResonatorId</c>, or <c>0</c> if <see cref="MaxResonators"/> is reached.
    /// </summary>
    public uint RegisterResonator(Vector3 position, float naturalFrequencyHz = DefaultNaturalFrequencyHz)
    {
        if (_resonators.Count >= MaxResonators)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        float safeFreq = float.IsFinite(naturalFrequencyHz)
            ? Math.Clamp(naturalFrequencyHz, MinNaturalFrequencyHz, MaxNaturalFrequencyHz)
            : DefaultNaturalFrequencyHz;

        uint id = _nextResonatorId++;
        int slot = _resonators.Count;
        _pendingStressImpulsePa[slot] = 0.0f;
        _capacitorVoltageV[slot] = 0.0f;
        _nextFluxEmitTick[slot] = 0UL;

        _resonators.Add(new SingingQuartzResonatorNode
        {
            ResonatorId = id,
            Position = safePos,
            NaturalFrequencyHz = safeFreq,
            QualityFactorQ = BaselineQualityFactorQ,
            PiezoCouplingCoeff = QuartzBaselineD11PcPerN,
            LatticeDisplacementM = 0.0f,
            LatticeVelocityMps = 0.0f,
            MechanicalStrain = 0.0f,
            MechanicalStressPa = 0.0f,
            OutputVoltageV = 0.0f,
            StoredChargeUc = 0.0f,
            StoredEnergyJ = 0.0f,
            SeismicCoupling01 = 0.0f,
            ResonanceMatch01 = 0.0f,
            NearbyCrystalVoxelCount = 0,
            IsActive = true
        });

        return id;
    }

    /// <summary>
    /// Tunes the natural resonant frequency (Hz) of <paramref name="resonatorId"/>.
    /// </summary>
    public bool SetNaturalFrequency(uint resonatorId, float naturalFrequencyHz)
    {
        if (!float.IsFinite(naturalFrequencyHz))
        {
            return false;
        }

        float clamped = Math.Clamp(naturalFrequencyHz, MinNaturalFrequencyHz, MaxNaturalFrequencyHz);
        Span<SingingQuartzResonatorNode> span = _resonators.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].ResonatorId == resonatorId)
            {
                span[i].NaturalFrequencyHz = clamped;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Injects a mechanical stress impulse (Pa) directly into <paramref name="resonatorId"/>.
    /// </summary>
    public bool PingResonator(uint resonatorId, float stressImpulsePa)
    {
        if (!float.IsFinite(stressImpulsePa) || stressImpulsePa <= 0.0f)
        {
            return false;
        }

        ReadOnlySpan<SingingQuartzResonatorNode> span = _resonators.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].ResonatorId == resonatorId && span[i].IsActive)
            {
                _pendingStressImpulsePa[i] = MathF.Min(_pendingStressImpulsePa[i] + stressImpulsePa, 2.0e7f);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Injects an attenuated mechanical stress impulse (Pa) into all active resonators within
    /// <paramref name="radiusMeters"/> of <paramref name="worldPos"/>. Returns count of excited resonators.
    /// </summary>
    public int PingAtPosition(Vector3 worldPos, float stressImpulsePa, float radiusMeters = 12.0f)
    {
        if (!float.IsFinite(stressImpulsePa) || stressImpulsePa <= 0.0f ||
            !float.IsFinite(radiusMeters) || radiusMeters <= 0.1f)
        {
            return 0;
        }

        float radiusSq = radiusMeters * radiusMeters;
        int hitCount = 0;
        ReadOnlySpan<SingingQuartzResonatorNode> span = _resonators.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (!span[i].IsActive) continue;

            float distSq = Vector3.DistanceSquared(span[i].Position, worldPos);
            if (distSq > radiusSq) continue;

            float dist = MathF.Sqrt(distSq);
            float attenuation = Math.Clamp(1.0f - (dist / radiusMeters), 0.05f, 1.0f);
            _pendingStressImpulsePa[i] = MathF.Min(_pendingStressImpulsePa[i] + (stressImpulsePa * attenuation), 2.0e7f);
            hitCount++;
        }

        return hitCount;
    }

    /// <summary>
    /// Looks up a registered resonator by <paramref name="resonatorId"/> without heap allocations.
    /// </summary>
    public bool TryGetResonator(uint resonatorId, out SingingQuartzResonatorNode node)
    {
        ReadOnlySpan<SingingQuartzResonatorNode> span = _resonators.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].ResonatorId == resonatorId)
            {
                node = span[i];
                return true;
            }
        }

        node = default;
        return false;
    }

    /// <summary>
    /// Copies active resonator nodes into <paramref name="destination"/> for lock-free snapshot publishing.
    /// </summary>
    public int CopyNodesTo(Span<SingingQuartzResonatorNode> destination)
    {
        ReadOnlySpan<SingingQuartzResonatorNode> span = _resonators.AsReadOnlySpan();
        int count = Math.Min(span.Length, destination.Length);
        span.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Clears oscillation displacement, velocity, and capacitor charge while keeping registered resonators.
    /// </summary>
    public void ResetOscillationState()
    {
        Span<SingingQuartzResonatorNode> span = _resonators.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            span[i].LatticeDisplacementM = 0.0f;
            span[i].LatticeVelocityMps = 0.0f;
            span[i].MechanicalStrain = 0.0f;
            span[i].MechanicalStressPa = 0.0f;
            span[i].OutputVoltageV = 0.0f;
            span[i].StoredChargeUc = 0.0f;
            span[i].StoredEnergyJ = 0.0f;
            span[i].SeismicCoupling01 = 0.0f;
            span[i].ResonanceMatch01 = 0.0f;
        }

        Array.Clear(_pendingStressImpulsePa, 0, _pendingStressImpulsePa.Length);
        Array.Clear(_capacitorVoltageV, 0, _capacitorVoltageV.Length);
        Array.Clear(_nextFluxEmitTick, 0, _nextFluxEmitTick.Length);
    }

    /// <summary>
    /// Resets all registered resonators and clears telemetry state without freeing underlying buffers.
    /// </summary>
    public void Reset()
    {
        _resonators.Clear();
        Array.Clear(_pendingStressImpulsePa, 0, _pendingStressImpulsePa.Length);
        Array.Clear(_capacitorVoltageV, 0, _capacitorVoltageV.Length);
        Array.Clear(_nextFluxEmitTick, 0, _nextFluxEmitTick.Length);
        _nextResonatorId = 1u;
        _latestSnapshot = default;

        _snapshotBufferIdx ^= 1;
        SingingQuartzResonatorSnapshotBuffer buf = _snapshotBuffers[_snapshotBufferIdx];
        buf.Summary = default;
        buf.NodeCount = 0;
        buf.Initialized = true;
        _snapshotBuffer.Publish(buf);
    }

    /// <summary>
    /// Advances all active piezoelectric crystal resonators by one deterministic 60 Hz tick,
    /// sampling local <see cref="IVoxelVolume"/> quartz/crystal/stone/ore strata and coupling
    /// crustal wave stress from <see cref="EarthPulseLoomEngine"/>.
    /// Strictly 0-byte steady-state GC allocation.
    /// </summary>
    public SingingQuartzResonatorSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        EarthPulseLoomEngine? seismicGrid = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        Span<SingingQuartzResonatorNode> nodes = _resonators.AsSpan();
        int activeCount = 0;
        int totalVoxelsSampled = 0;
        float totalOutputVoltageV = 0.0f;
        float peakOutputVoltageV = 0.0f;
        float totalStoredEnergyJ = 0.0f;
        float sumQualityFactorQ = 0.0f;
        float peakMechanicalStressPa = 0.0f;
        float sumResonanceMatch01 = 0.0f;

        const float surfaceMassDensityKgM2 = QuartzDensityKgM3 * EffectiveCrystalLengthM;
        const float subDt = FixedDeltaTime / OscillatorSubSteps;

        for (int i = 0; i < nodes.Length; i++)
        {
            ref SingingQuartzResonatorNode node = ref nodes[i];
            if (!node.IsActive)
            {
                continue;
            }

            activeCount++;

            // 1. Sample surrounding IVoxelVolume quartz/crystal/stone/ore strata for Q-factor & d_ij coupling boost
            SampleCrystalStrata(
                node.Position,
                voxelVolume,
                out float qBoosted,
                out float dCoeffBoosted,
                out int crystalVoxelCount,
                out int voxelsSampled);

            node.QualityFactorQ = qBoosted;
            node.PiezoCouplingCoeff = dCoeffBoosted;
            node.NearbyCrystalVoxelCount = crystalVoxelCount;
            totalVoxelsSampled += voxelsSampled;

            // 2. Sample EarthPulseLoomEngine wave stress, ground acceleration, and drive frequency
            float omega0 = MathF.Tau * Math.Clamp(node.NaturalFrequencyHz, MinNaturalFrequencyHz, MaxNaturalFrequencyHz);
            SampleSeismicExcitation(
                node.Position,
                omega0,
                qBoosted,
                seismicGrid,
                out float seismicDriveStressPa,
                out float seismicCoupling01,
                out float resonanceMatch01,
                out float resonanceGain);

            node.SeismicCoupling01 = seismicCoupling01;
            node.ResonanceMatch01 = resonanceMatch01;

            // 2b. Sample shared CausalFluxBus (SeismicStrain & KineticShockwave) to excite lattice strain
            float busDriveStressPa = 0.0f;
            if (fluxBus != null && fluxBus.ActiveCount > 0)
            {
                float busSeismicStrain = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                float busShockwave = fluxBus.Sample(node.Position, CausalFluxKind.KineticShockwave, microTickIndex);
                float combinedBusFlux = busSeismicStrain + busShockwave;
                if (combinedBusFlux > 0.0f)
                {
                    busDriveStressPa = Math.Clamp(
                        (busSeismicStrain * 65_000.0f) + (busShockwave * 85_000.0f),
                        0.0f,
                        2.5e6f);
                    node.SeismicCoupling01 = Math.Clamp(node.SeismicCoupling01 + (combinedBusFlux * 0.25f), 0.0f, 1.0f);
                    if (node.ResonanceMatch01 <= 0.0f && busSeismicStrain > 0.01f)
                    {
                        float busMatch = Math.Clamp(busSeismicStrain * 0.35f, 0.0f, 0.75f);
                        node.ResonanceMatch01 = busMatch;
                        resonanceMatch01 = busMatch;
                    }
                }
            }

            // 3. Combine seismic drive with CausalFluxBus excitation and any queued mechanical/ping impulse
            float pingStressPa = _pendingStressImpulsePa[i];
            _pendingStressImpulsePa[i] = 0.0f;

            float drivenStressPa = (seismicDriveStressPa * resonanceGain) + busDriveStressPa;
            float totalAppliedStressPa = drivenStressPa + pingStressPa;
            if (!float.IsFinite(totalAppliedStressPa))
            {
                totalAppliedStressPa = 0.0f;
            }

            // 4. Sub-stepped damped driven harmonic oscillator (symplectic Euler, unconditionally stable)
            float x = float.IsFinite(node.LatticeDisplacementM) ? node.LatticeDisplacementM : 0.0f;
            float v = float.IsFinite(node.LatticeVelocityMps) ? node.LatticeVelocityMps : 0.0f;
            float dampingRate = omega0 / MathF.Max(1.0f, qBoosted);
            float omega0Sq = omega0 * omega0;

            for (int s = 0; s < OscillatorSubSteps; s++)
            {
                // Apply ping stress as a crisp first-substep impulse and seismic/flux wave stress continuously
                float substepStressPa = drivenStressPa + (s == 0 ? pingStressPa * OscillatorSubSteps : 0.0f);
                float accel = (substepStressPa / surfaceMassDensityKgM2) - (dampingRate * v) - (omega0Sq * x);
                if (!float.IsFinite(accel)) accel = 0.0f;

                v = Math.Clamp(v + (accel * subDt), -MaxLatticeVelocityMps, MaxLatticeVelocityMps);
                x = Math.Clamp(x + (v * subDt), -MaxLatticeDisplacementM, MaxLatticeDisplacementM);
            }

            if (MathF.Abs(x) < 1.0e-9f && MathF.Abs(v) < 1.0e-7f && MathF.Abs(totalAppliedStressPa) < 1.0e-3f)
            {
                x = 0.0f;
                v = 0.0f;
            }

            node.LatticeDisplacementM = x;
            node.LatticeVelocityMps = v;

            // 5. Mechanical strain & piezoelectric constitutive voltage: V_out ∝ d_ij * sigma
            float strain = MathF.Abs(x) / EffectiveCrystalLengthM;
            float internalElasticStressPa = surfaceMassDensityKgM2 * omega0Sq * MathF.Abs(x);
            float effectiveStressPa = internalElasticStressPa + (0.25f * MathF.Abs(totalAppliedStressPa));
            if (!float.IsFinite(effectiveStressPa)) effectiveStressPa = 0.0f;

            // Q = N * d_eff * (sigma * A_eff) -> V = Q / C_crystal
            float dMetersPerVolt = dCoeffBoosted * 1.0e-12f;
            float inducedChargeCoulombs = CrystalStackPlateCount * dMetersPerVolt * (effectiveStressPa * EffectiveCrystalAreaM2);
            float outputVoltageV = Math.Clamp(inducedChargeCoulombs / CrystalElementCapacitanceFarads, 0.0f, MaxOutputVoltageV);

            node.MechanicalStrain = strain;
            node.MechanicalStressPa = effectiveStressPa;
            node.OutputVoltageV = outputVoltageV;

            // 6. Full-wave rectified electrostatic storage bank (RC charge + slow dielectric leakage)
            float capV = _capacitorVoltageV[i];
            if (outputVoltageV > capV + RectifierDiodeDropV)
            {
                float targetV = outputVoltageV - RectifierDiodeDropV;
                float chargeAlpha = Math.Clamp(6.5f * FixedDeltaTime, 0.0f, 1.0f);
                capV += (targetV - capV) * chargeAlpha;
            }
            else
            {
                // Dielectric leakage decay (~20s time constant)
                capV *= MathF.Exp(-0.05f * FixedDeltaTime);
                if (capV < 1.0e-4f) capV = 0.0f;
            }

            capV = Math.Clamp(capV, 0.0f, MaxOutputVoltageV);
            _capacitorVoltageV[i] = capV;

            node.StoredChargeUc = capV * StorageBankCapacitanceFarads * 1.0e6f;
            node.StoredEnergyJ = 0.5f * StorageBankCapacitanceFarads * capV * capV;

            // 6b. Emit BioElectricSomatic & SeismicStrain into shared CausalFluxBus on high-voltage resonance
            if (fluxBus != null && outputVoltageV >= 25.0f && microTickIndex >= _nextFluxEmitTick[i])
            {
                _nextFluxEmitTick[i] = microTickIndex + 4;
                float bioMag = Math.Clamp(outputVoltageV / 250.0f, 0.10f, 4.0f);
                float bioRadius = Math.Clamp(8.0f + (outputVoltageV * 0.04f), 8.0f, 28.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    node.Position,
                    bioMag,
                    bioRadius,
                    microTickIndex,
                    CausalFluxKind.BioElectricSomatic,
                    sourcePillarId: 11));

                if (resonanceMatch01 >= 0.25f || effectiveStressPa >= 50_000.0f)
                {
                    float strainMag = Math.Clamp(effectiveStressPa / 400_000.0f, 0.10f, 3.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        strainMag,
                        bioRadius,
                        microTickIndex,
                        CausalFluxKind.SeismicStrain,
                        sourcePillarId: 11));
                }
            }

            // 7. Aggregate summary telemetry
            totalOutputVoltageV += outputVoltageV;
            if (outputVoltageV > peakOutputVoltageV) peakOutputVoltageV = outputVoltageV;
            totalStoredEnergyJ += node.StoredEnergyJ;
            sumQualityFactorQ += qBoosted;
            if (effectiveStressPa > peakMechanicalStressPa) peakMechanicalStressPa = effectiveStressPa;
            sumResonanceMatch01 += resonanceMatch01;
        }

        _latestSnapshot = new SingingQuartzResonatorSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveResonatorCount = activeCount,
            TotalOutputVoltageV = totalOutputVoltageV,
            PeakOutputVoltageV = peakOutputVoltageV,
            TotalStoredEnergyJ = totalStoredEnergyJ,
            MeanQualityFactorQ = activeCount > 0 ? sumQualityFactorQ / activeCount : BaselineQualityFactorQ,
            PeakMechanicalStressPa = peakMechanicalStressPa,
            MeanResonanceMatch01 = activeCount > 0 ? sumResonanceMatch01 / activeCount : 0.0f,
            CoupledVoxelsSampled = totalVoxelsSampled
        };

        PublishDoubleBufferedSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishDoubleBufferedSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        SingingQuartzResonatorSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleCrystalStrata(
        Vector3 position,
        IVoxelVolume? voxelVolume,
        out float qualityFactorQ,
        out float piezoCouplingCoeff,
        out int crystalVoxelCount,
        out int voxelsSampled)
    {
        if (voxelVolume == null)
        {
            qualityFactorQ = BaselineQualityFactorQ;
            piezoCouplingCoeff = QuartzBaselineD11PcPerN;
            crystalVoxelCount = 0;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(position.X);
        int cy = (int)MathF.Floor(position.Y);
        int cz = (int)MathF.Floor(position.Z);

        int crystals = 0;
        float crystalAffinityScore = 0.0f;
        float rigidClampingScore = 0.0f;
        int fluidCount = 0;
        int count = 0;

        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    Voxel v = voxelVolume.GetVoxel(cx + dx, cy + dy, cz + dz);
                    count++;
                    if (v.IsAir) continue;

                    if (v.IsFluid)
                    {
                        fluidCount++;
                        continue;
                    }

                    MaterialId mat = v.Material;
                    if (mat is MaterialId.GemCrystal or MaterialId.RockQuartzite or MaterialId.GemAmethyst)
                    {
                        crystals++;
                        crystalAffinityScore += 1.0f;
                        rigidClampingScore += 0.45f;
                    }
                    else if (mat is MaterialId.GemDiamond or MaterialId.GemSapphire or MaterialId.GemEmerald
                             or MaterialId.GemRuby or MaterialId.GemOpal or MaterialId.ShatteredSpireStone or MaterialId.OreSkyStone)
                    {
                        crystals++;
                        crystalAffinityScore += 0.75f;
                        rigidClampingScore += 0.40f;
                    }
                    else
                    {
                        MaterialCategory cat = MaterialRegistry.GetCategory(mat);
                        switch (cat)
                        {
                            case MaterialCategory.MetamorphicRock:
                            case MaterialCategory.IgneousIntrusiveRock:
                                rigidClampingScore += 0.30f;
                                break;
                            case MaterialCategory.IgneousExtrusiveRock:
                            case MaterialCategory.Ore:
                                rigidClampingScore += 0.22f;
                                break;
                            case MaterialCategory.SedimentaryRock:
                                rigidClampingScore += 0.12f;
                                break;
                        }
                    }
                }
            }
        }

        float viscousDampingPenalty = fluidCount * 0.45f;
        float rawQ = BaselineQualityFactorQ + (crystalAffinityScore * 4.5f) + (rigidClampingScore * 0.85f) - viscousDampingPenalty;
        qualityFactorQ = Math.Clamp(rawQ, 6.0f, MaxQualityFactorQ);

        // Coupled crystal strata enhance piezoelectric charge coefficient d_eff
        float couplingBoost = 1.0f + Math.Clamp((crystalAffinityScore * 0.16f) + (rigidClampingScore * 0.015f), 0.0f, 4.2f);
        piezoCouplingCoeff = QuartzBaselineD11PcPerN * couplingBoost;
        crystalVoxelCount = crystals;
        voxelsSampled = count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleSeismicExcitation(
        Vector3 position,
        float omega0,
        float qualityFactorQ,
        EarthPulseLoomEngine? seismicGrid,
        out float driveStressPa,
        out float seismicCoupling01,
        out float resonanceMatch01,
        out float resonanceGain)
    {
        if (seismicGrid == null)
        {
            driveStressPa = 0.0f;
            seismicCoupling01 = 0.0f;
            resonanceMatch01 = 0.0f;
            resonanceGain = 1.0f;
            return;
        }

        seismicGrid.WorldToGrid(position, out int gx, out int gz);
        ref readonly CrustalStressCell cell = ref seismicGrid.GetCell(gx, gz);
        float groundAccelMs2 = seismicGrid.SampleGroundAcceleration(position);

        float absVel = MathF.Abs(cell.WaveVelocity);
        float absAmp = MathF.Abs(cell.WaveAmplitude);

        if (absVel < 1.0e-5f && absAmp < 1.0e-6f && groundAccelMs2 < 1.0e-4f && cell.ShearStressPa < 1.0f)
        {
            driveStressPa = 0.0f;
            seismicCoupling01 = 0.0f;
            resonanceMatch01 = 0.0f;
            resonanceGain = 1.0f;
            return;
        }

        // Crustal shear acoustic impedance Z = rho * c_s (Pa * s / m)
        const float crustalImpedance = EarthPulseLoomEngine.CrustalDensityKgM3 * EarthPulseLoomEngine.WaveSpeedMps;
        float waveStressPa = crustalImpedance * cell.WaveVelocity;
        float inertialStressPa = QuartzDensityKgM3 * EffectiveCrystalLengthM * groundAccelMs2;

        // Dynamic crustal shear modulation couples accumulated shear stress when elastic waves are moving
        float waveActivity01 = Math.Clamp((absVel * 0.45f) + (absAmp * 3.0f), 0.0f, 1.0f);
        float shearModulationPa = cell.ShearStressPa * waveActivity01 * 0.25f;
        float shearSign = cell.WaveVelocity >= 0.0f ? 1.0f : -1.0f;

        driveStressPa = waveStressPa + (shearSign * (inertialStressPa + shearModulationPa));
        if (!float.IsFinite(driveStressPa)) driveStressPa = 0.0f;

        seismicCoupling01 = Math.Clamp(
            (absVel / 4.0f) + (groundAccelMs2 / 15.0f) + (cell.ShearStressPa / EarthPulseLoomEngine.DefaultRockFractureThresholdPa) * 0.5f,
            0.0f,
            1.0f);

        // Estimate dominant local angular frequency from wave velocity-to-amplitude ratio
        if (absVel > 1.0e-4f || absAmp > 1.0e-4f)
        {
            float omegaDrive = Math.Clamp(absVel / MathF.Max(absAmp, 0.015f), 1.0f, 160.0f);
            float ratio = omegaDrive / MathF.Max(omega0, 0.5f);
            float detune = ratio - (1.0f / MathF.Max(ratio, 0.05f));
            float selectivity = MathF.Max(1.0f, qualityFactorQ * 0.12f);
            resonanceMatch01 = 1.0f / (1.0f + (selectivity * detune * detune));
            resonanceGain = 1.0f + (resonanceMatch01 * MathF.Sqrt(MathF.Max(1.0f, qualityFactorQ)) * 0.35f);
        }
        else
        {
            resonanceMatch01 = 0.0f;
            resonanceGain = 1.0f;
        }
    }
}
