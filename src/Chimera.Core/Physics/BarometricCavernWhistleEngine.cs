using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Semantic barometric cavern whistle warning tier derived from draft velocity,
/// Helmholtz/Strouhal tone intensity, weather front pressure drops, and seismic precursors.
/// </summary>
public enum BarometricAlertLevel : byte
{
    Calm = 0,
    DraftAdvisory = 1,
    StormFront = 2,
    SeismicPrecursor = 3,
    CriticalSurge = 4
}

/// <summary>
/// Unmanaged 4-byte packed state for a single barometric cavern whistle / Helmholtz bulkhead resonator.
/// Pure C#, zero heap allocations inside <see cref="BarometricCavernWhistleEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BarometricWhistleNode : IEquatable<BarometricWhistleNode>
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 OrificeNormal;
    public float OrificeAreaM2;
    public float NeckLengthM;
    public float CavernVolumeM3;
    public float ExternalPressurePa;
    public float CavernPressurePa;
    public float PressureDeltaPa;
    public float DraftVelocityMps;
    public float VolumetricFlowM3s;
    public float HelmholtzFreqHz;
    public float StrouhalSheddingHz;
    public float ResonanceMatch01;
    public float ToneIntensityDb;
    public float AcousticPowerWatts;
    public float EnclosureSeal01;
    public float StormWarning01;
    public float SeismicPrecursor01;
    public float SpeedOfSoundMps;
    public float AirTemperatureK;
    public int NearbySolidCount;
    public int NearbyAirCount;
    public ulong LastEmitTick;
    public BarometricAlertLevel AlertLevel;
    public bool IsThroatObstructed;
    public bool IsActive;

    public readonly bool Equals(BarometricWhistleNode other) =>
        NodeId == other.NodeId &&
        Position.Equals(other.Position) &&
        OrificeNormal.Equals(other.OrificeNormal) &&
        OrificeAreaM2.Equals(other.OrificeAreaM2) &&
        NeckLengthM.Equals(other.NeckLengthM) &&
        CavernVolumeM3.Equals(other.CavernVolumeM3) &&
        ExternalPressurePa.Equals(other.ExternalPressurePa) &&
        CavernPressurePa.Equals(other.CavernPressurePa) &&
        PressureDeltaPa.Equals(other.PressureDeltaPa) &&
        DraftVelocityMps.Equals(other.DraftVelocityMps) &&
        VolumetricFlowM3s.Equals(other.VolumetricFlowM3s) &&
        HelmholtzFreqHz.Equals(other.HelmholtzFreqHz) &&
        StrouhalSheddingHz.Equals(other.StrouhalSheddingHz) &&
        ResonanceMatch01.Equals(other.ResonanceMatch01) &&
        ToneIntensityDb.Equals(other.ToneIntensityDb) &&
        AcousticPowerWatts.Equals(other.AcousticPowerWatts) &&
        EnclosureSeal01.Equals(other.EnclosureSeal01) &&
        StormWarning01.Equals(other.StormWarning01) &&
        SeismicPrecursor01.Equals(other.SeismicPrecursor01) &&
        SpeedOfSoundMps.Equals(other.SpeedOfSoundMps) &&
        AirTemperatureK.Equals(other.AirTemperatureK) &&
        NearbySolidCount == other.NearbySolidCount &&
        NearbyAirCount == other.NearbyAirCount &&
        LastEmitTick == other.LastEmitTick &&
        AlertLevel == other.AlertLevel &&
        IsThroatObstructed == other.IsThroatObstructed &&
        IsActive == other.IsActive;

    public override readonly bool Equals(object? obj) => obj is BarometricWhistleNode other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(NodeId);
        hash.Add(Position);
        hash.Add(HelmholtzFreqHz);
        hash.Add(DraftVelocityMps);
        hash.Add(ToneIntensityDb);
        hash.Add(AlertLevel);
        hash.Add(IsThroatObstructed);
        hash.Add(IsActive);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="BarometricCavernWhistleEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BarometricWhistleSnapshotFrame : IEquatable<BarometricWhistleSnapshotFrame>
{
    public ulong MicroTickIndex;
    public int ActiveWhistleCount;
    public int WarningWhistleCount;
    public int StormAlertCount;
    public int SeismicAlertCount;
    public int ObstructedCount;
    public float PeakToneIntensityDb;
    public float MeanHelmholtzFreqHz;
    public float PeakPressureDeltaPa;
    public float PeakDraftVelocityMps;
    public float MeanEnclosureSeal01;
    public float PeakStormWarning01;
    public float PeakSeismicPrecursor01;
    public BarometricAlertLevel NetworkAlertLevel;
    public ulong TotalShockwavesEmitted;

    public readonly bool Equals(BarometricWhistleSnapshotFrame other) =>
        MicroTickIndex == other.MicroTickIndex &&
        ActiveWhistleCount == other.ActiveWhistleCount &&
        WarningWhistleCount == other.WarningWhistleCount &&
        StormAlertCount == other.StormAlertCount &&
        SeismicAlertCount == other.SeismicAlertCount &&
        ObstructedCount == other.ObstructedCount &&
        PeakToneIntensityDb.Equals(other.PeakToneIntensityDb) &&
        MeanHelmholtzFreqHz.Equals(other.MeanHelmholtzFreqHz) &&
        PeakPressureDeltaPa.Equals(other.PeakPressureDeltaPa) &&
        PeakDraftVelocityMps.Equals(other.PeakDraftVelocityMps) &&
        MeanEnclosureSeal01.Equals(other.MeanEnclosureSeal01) &&
        PeakStormWarning01.Equals(other.PeakStormWarning01) &&
        PeakSeismicPrecursor01.Equals(other.PeakSeismicPrecursor01) &&
        NetworkAlertLevel == other.NetworkAlertLevel &&
        TotalShockwavesEmitted == other.TotalShockwavesEmitted;

    public override readonly bool Equals(object? obj) => obj is BarometricWhistleSnapshotFrame other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(MicroTickIndex);
        hash.Add(ActiveWhistleCount);
        hash.Add(PeakToneIntensityDb);
        hash.Add(PeakPressureDeltaPa);
        hash.Add(PeakDraftVelocityMps);
        hash.Add(NetworkAlertLevel);
        hash.Add(TotalShockwavesEmitted);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Reference-typed double-buffered snapshot packet published by <see cref="BarometricCavernWhistleEngine"/>
/// for lock-free Godot presentation consumption with 0-byte steady-state GC.
/// </summary>
public sealed class BarometricWhistleSnapshotBuffer
{
    public BarometricWhistleSnapshotFrame Summary;
    public readonly BarometricWhistleNode[] Nodes = new BarometricWhistleNode[BarometricCavernWhistleEngine.MaxWhistles];
    public int NodeCount;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic barometric cavern whistle, Helmholtz pressure-drop siren,
/// and subterranean draft warning network engine.
/// Models Helmholtz chamber resonance (<c>f_0 = (c / 2pi) * sqrt(A / (V * L_eff))</c>),
/// orifice Bernoulli draft velocity from <see cref="AtmosphericWeatherEngine"/> /
/// <see cref="DfAtmosphericWeatherEngine"/> storm pressure drops and <see cref="IVoxelVolume"/>
/// sealed bulkheads, Strouhal vortex-shedding lock-in tone intensity (dB),
/// <see cref="TectonicSeismicGridEngine"/> crustal compression precursors, and
/// <see cref="CausalFluxBus"/> acoustic shockwave emission &amp; strain/hydrology sampling.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class BarometricCavernWhistleEngine
{
    public const int MaxWhistles = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    // SI atmospheric, acoustic, and fluid mechanics constants
    public const float StandardAtmosphericPressurePa = 101325.0f;
    public const float StandardAirTemperatureK = 293.15f;
    public const float SpecificGasConstantAir = 287.058f;
    public const float AdiabaticIndexAir = 1.4f;
    public const float GravityMps2 = 9.80665f;
    public const float ReferenceAcousticPressurePa = 2.0e-5f;
    public const float StrouhalNumber = 0.21f;
    public const float OrificeDischargeCoeff = 0.62f;
    public const float LabiumEdgeThicknessM = 0.014f;
    public const float BarometricScaleDecayPerM = 0.00012f;

    public const float DefaultOrificeAreaM2 = 0.065f;
    public const float MinOrificeAreaM2 = 0.005f;
    public const float MaxOrificeAreaM2 = 1.50f;
    public const float DefaultNeckLengthM = 0.35f;
    public const float MinNeckLengthM = 0.05f;
    public const float MaxNeckLengthM = 4.00f;
    public const float DefaultCavernVolumeM3 = 64.0f;
    public const float MinCavernVolumeM3 = 1.0f;
    public const float MaxCavernVolumeM3 = 4096.0f;

    public const float MaxDraftVelocityMps = 120.0f;
    public const float MaxPressureDeltaPa = 25000.0f;
    public const float MaxToneIntensityDb = 138.0f;
    public const float ShockwaveEmitThresholdDb = 72.0f;
    public const float CriticalJetVelocityMps = 0.85f;
    private const int SampleRadiusVoxels = 2;
    private const ulong FluxEmitCooldownTicks = 6UL;
    private const byte WhistlePillarId = 14;

    private readonly ContiguousBuffer<BarometricWhistleNode> _nodes;
    private readonly float[] _baseCavernVolumeM3;
    private readonly float[] _pendingSurgePa;
    private readonly float[] _externalSurgeBiasPa;
    private readonly ulong[] _nextFluxEmitTick;
    private readonly BarometricWhistleSnapshotBuffer[] _snapshotBuffers;
    private readonly DoubleBufferedSnapshot<BarometricWhistleSnapshotBuffer> _snapshotBuffer;
    private CausalFluxBus? _fluxBus;
    private int _snapshotBufferIdx;
    private uint _nextNodeId;
    private ulong _totalShockwavesEmitted;
    private BarometricWhistleSnapshotFrame _latestSnapshot;

    public BarometricCavernWhistleEngine()
    {
        _nodes = new ContiguousBuffer<BarometricWhistleNode>(MaxWhistles);
        _baseCavernVolumeM3 = new float[MaxWhistles];
        _pendingSurgePa = new float[MaxWhistles];
        _externalSurgeBiasPa = new float[MaxWhistles];
        _nextFluxEmitTick = new ulong[MaxWhistles];
        _snapshotBuffers = new[]
        {
            new BarometricWhistleSnapshotBuffer(),
            new BarometricWhistleSnapshotBuffer()
        };
        _snapshotBuffer = new DoubleBufferedSnapshot<BarometricWhistleSnapshotBuffer>(_snapshotBuffers[0]);
        _nextNodeId = 1u;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for acoustic shockwave emission
    /// and cross-pillar <see cref="CausalFluxKind.SeismicStrain"/> / <see cref="CausalFluxKind.HydrologyPressure"/> sampling.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;

    public int WhistleCount => _nodes.Count;
    public BarometricWhistleSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<BarometricWhistleSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<BarometricWhistleNode> Nodes => _nodes.AsReadOnlySpan();

    /// <summary>
    /// Registers a barometric cavern whistle bulkhead resonator at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxWhistles"/> is reached.
    /// </summary>
    public uint RegisterWhistle(
        Vector3 position,
        float orificeAreaM2 = DefaultOrificeAreaM2,
        float cavernVolumeM3 = DefaultCavernVolumeM3,
        float neckLengthM = DefaultNeckLengthM,
        Vector3? orificeNormal = null)
    {
        if (_nodes.Count >= MaxWhistles)
        {
            return 0u;
        }

        Vector3 safePos = SanitizeVector(position, Vector3.Zero);
        Vector3 normal = SanitizeNormal(orificeNormal ?? Vector3.UnitY);
        float safeArea = SanitizeClamp(orificeAreaM2, MinOrificeAreaM2, MaxOrificeAreaM2, DefaultOrificeAreaM2);
        float safeVol = SanitizeClamp(cavernVolumeM3, MinCavernVolumeM3, MaxCavernVolumeM3, DefaultCavernVolumeM3);
        float safeNeck = SanitizeClamp(neckLengthM, MinNeckLengthM, MaxNeckLengthM, DefaultNeckLengthM);

        float nominalPressurePa = ComputeAltitudePressurePa(safePos.Y);
        float speedOfSound = ComputeSpeedOfSound(StandardAirTemperatureK);
        float helmholtzHz = ComputeHelmholtzFrequencyHz(speedOfSound, safeArea, safeVol, safeNeck);

        uint id = _nextNodeId++;
        int slot = _nodes.Count;
        _baseCavernVolumeM3[slot] = safeVol;
        _pendingSurgePa[slot] = 0.0f;
        _externalSurgeBiasPa[slot] = 0.0f;
        _nextFluxEmitTick[slot] = 0UL;

        _nodes.Add(new BarometricWhistleNode
        {
            NodeId = id,
            Position = safePos,
            OrificeNormal = normal,
            OrificeAreaM2 = safeArea,
            NeckLengthM = safeNeck,
            CavernVolumeM3 = safeVol,
            ExternalPressurePa = nominalPressurePa,
            CavernPressurePa = nominalPressurePa,
            PressureDeltaPa = 0.0f,
            DraftVelocityMps = 0.0f,
            VolumetricFlowM3s = 0.0f,
            HelmholtzFreqHz = helmholtzHz,
            StrouhalSheddingHz = 0.0f,
            ResonanceMatch01 = 0.0f,
            ToneIntensityDb = 0.0f,
            AcousticPowerWatts = 0.0f,
            EnclosureSeal01 = 0.5f,
            StormWarning01 = 0.0f,
            SeismicPrecursor01 = 0.0f,
            SpeedOfSoundMps = speedOfSound,
            AirTemperatureK = StandardAirTemperatureK,
            NearbySolidCount = 0,
            NearbyAirCount = 0,
            LastEmitTick = 0UL,
            AlertLevel = BarometricAlertLevel.Calm,
            IsThroatObstructed = false,
            IsActive = true
        });

        return id;
    }

    /// <summary>
    /// Updates the orifice throat cross-sectional area (<c>m^2</c>) for <paramref name="nodeId"/>.
    /// </summary>
    public bool SetOrificeArea(uint nodeId, float orificeAreaM2)
    {
        if (!float.IsFinite(orificeAreaM2)) return false;
        float clamped = Math.Clamp(orificeAreaM2, MinOrificeAreaM2, MaxOrificeAreaM2);
        Span<BarometricWhistleNode> span = _nodes.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].NodeId == nodeId)
            {
                span[i].OrificeAreaM2 = clamped;
                span[i].HelmholtzFreqHz = ComputeHelmholtzFrequencyHz(
                    span[i].SpeedOfSoundMps, clamped, span[i].CavernVolumeM3, span[i].NeckLengthM);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Updates the baseline cavern resonator chamber volume (<c>m^3</c>) for <paramref name="nodeId"/>.
    /// </summary>
    public bool SetCavernVolume(uint nodeId, float cavernVolumeM3)
    {
        if (!float.IsFinite(cavernVolumeM3)) return false;
        float clamped = Math.Clamp(cavernVolumeM3, MinCavernVolumeM3, MaxCavernVolumeM3);
        Span<BarometricWhistleNode> span = _nodes.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].NodeId == nodeId)
            {
                _baseCavernVolumeM3[i] = clamped;
                span[i].CavernVolumeM3 = clamped;
                span[i].HelmholtzFreqHz = ComputeHelmholtzFrequencyHz(
                    span[i].SpeedOfSoundMps, span[i].OrificeAreaM2, clamped, span[i].NeckLengthM);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Injects an external barometric pressure surge/drop (in Pascals; negative = storm low-pressure trough)
    /// at <paramref name="nodeId"/>.
    /// </summary>
    public bool InjectPressureSurge(uint nodeId, float deltaPressurePa)
    {
        if (!float.IsFinite(deltaPressurePa) || MathF.Abs(deltaPressurePa) < 1.0e-3f) return false;
        ReadOnlySpan<BarometricWhistleNode> span = _nodes.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].NodeId == nodeId && span[i].IsActive)
            {
                _pendingSurgePa[i] = Math.Clamp(_pendingSurgePa[i] + deltaPressurePa, -MaxPressureDeltaPa, MaxPressureDeltaPa);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Injects an attenuated external barometric pressure surge/drop (Pa) across all active whistles
    /// within <paramref name="radiusMeters"/> of <paramref name="worldPos"/>.
    /// </summary>
    public int InjectPressureSurgeAtPosition(Vector3 worldPos, float deltaPressurePa, float radiusMeters = 32.0f)
    {
        if (!float.IsFinite(deltaPressurePa) || MathF.Abs(deltaPressurePa) < 1.0e-3f ||
            !float.IsFinite(radiusMeters) || radiusMeters <= 0.1f)
        {
            return 0;
        }

        float radiusSq = radiusMeters * radiusMeters;
        int hitCount = 0;
        ReadOnlySpan<BarometricWhistleNode> span = _nodes.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (!span[i].IsActive) continue;
            float distSq = Vector3.DistanceSquared(span[i].Position, worldPos);
            if (distSq > radiusSq) continue;

            float attenuation = Math.Clamp(1.0f - (MathF.Sqrt(distSq) / radiusMeters), 0.10f, 1.0f);
            _pendingSurgePa[i] = Math.Clamp(
                _pendingSurgePa[i] + (deltaPressurePa * attenuation),
                -MaxPressureDeltaPa,
                MaxPressureDeltaPa);
            hitCount++;
        }

        return hitCount;
    }

    /// <summary>
    /// Injects a global barometric pressure surge/drop (Pa) across all active whistles.
    /// </summary>
    public int InjectPressureSurgeAll(float deltaPressurePa)
    {
        if (!float.IsFinite(deltaPressurePa) || MathF.Abs(deltaPressurePa) < 1.0e-3f) return 0;
        int hitCount = 0;
        ReadOnlySpan<BarometricWhistleNode> span = _nodes.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (!span[i].IsActive) continue;
            _pendingSurgePa[i] = Math.Clamp(_pendingSurgePa[i] + deltaPressurePa, -MaxPressureDeltaPa, MaxPressureDeltaPa);
            hitCount++;
        }
        return hitCount;
    }

    /// <summary>
    /// Looks up a registered whistle node by <paramref name="nodeId"/> without heap allocations.
    /// </summary>
    public bool TryGetWhistle(uint nodeId, out BarometricWhistleNode node)
    {
        ReadOnlySpan<BarometricWhistleNode> span = _nodes.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].NodeId == nodeId)
            {
                node = span[i];
                return true;
            }
        }
        node = default;
        return false;
    }

    /// <summary>
    /// Copies active whistle nodes into <paramref name="destination"/> for lock-free snapshot publishing.
    /// </summary>
    public int CopyNodesTo(Span<BarometricWhistleNode> destination)
    {
        ReadOnlySpan<BarometricWhistleNode> span = _nodes.AsReadOnlySpan();
        int count = Math.Min(span.Length, destination.Length);
        span.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Resets transient pressure surges, airflow velocity, and acoustic tone telemetry while keeping registered nodes.
    /// </summary>
    public void ResetAcousticState()
    {
        Span<BarometricWhistleNode> span = _nodes.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            float nominalP = ComputeAltitudePressurePa(span[i].Position.Y);
            span[i].ExternalPressurePa = nominalP;
            span[i].CavernPressurePa = nominalP;
            span[i].PressureDeltaPa = 0.0f;
            span[i].DraftVelocityMps = 0.0f;
            span[i].VolumetricFlowM3s = 0.0f;
            span[i].StrouhalSheddingHz = 0.0f;
            span[i].ResonanceMatch01 = 0.0f;
            span[i].ToneIntensityDb = 0.0f;
            span[i].AcousticPowerWatts = 0.0f;
            span[i].StormWarning01 = 0.0f;
            span[i].SeismicPrecursor01 = 0.0f;
            span[i].AlertLevel = BarometricAlertLevel.Calm;
        }

        Array.Clear(_pendingSurgePa, 0, _pendingSurgePa.Length);
        Array.Clear(_externalSurgeBiasPa, 0, _externalSurgeBiasPa.Length);
        Array.Clear(_nextFluxEmitTick, 0, _nextFluxEmitTick.Length);
    }

    /// <summary>
    /// Clears all registered whistle nodes and resets telemetry without freeing preallocated buffers.
    /// </summary>
    public void Reset()
    {
        _nodes.Clear();
        Array.Clear(_baseCavernVolumeM3, 0, _baseCavernVolumeM3.Length);
        Array.Clear(_pendingSurgePa, 0, _pendingSurgePa.Length);
        Array.Clear(_externalSurgeBiasPa, 0, _externalSurgeBiasPa.Length);
        Array.Clear(_nextFluxEmitTick, 0, _nextFluxEmitTick.Length);
        _nextNodeId = 1u;
        _totalShockwavesEmitted = 0UL;
        _latestSnapshot = default;

        _snapshotBufferIdx ^= 1;
        BarometricWhistleSnapshotBuffer buf = _snapshotBuffers[_snapshotBufferIdx];
        buf.Summary = default;
        buf.NodeCount = 0;
        buf.Initialized = true;
        _snapshotBuffer.Publish(buf);
    }

    /// <summary>
    /// Computes pure Helmholtz cavity resonance frequency:
    /// <c>f_0 = (c / (2 * pi)) * sqrt(A / (V * L_eff))</c> with Rayleigh flanged end correction.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeHelmholtzFrequencyHz(
        float speedOfSoundMps,
        float orificeAreaM2,
        float cavernVolumeM3,
        float neckLengthM)
    {
        float c = SanitizeClamp(speedOfSoundMps, 200.0f, 600.0f, 343.2f);
        float area = SanitizeClamp(orificeAreaM2, MinOrificeAreaM2, MaxOrificeAreaM2, DefaultOrificeAreaM2);
        float vol = SanitizeClamp(cavernVolumeM3, MinCavernVolumeM3, MaxCavernVolumeM3, DefaultCavernVolumeM3);
        float neck = SanitizeClamp(neckLengthM, MinNeckLengthM, MaxNeckLengthM, DefaultNeckLengthM);

        float diameterM = MathF.Sqrt((4.0f * area) / MathF.PI);
        float effectiveLengthM = neck + (0.85f * diameterM);
        float freq = (c / MathF.Tau) * MathF.Sqrt(area / (vol * effectiveLengthM));
        return float.IsFinite(freq) ? freq : 0.0f;
    }

    /// <summary>
    /// Advances all active barometric cavern whistles by one deterministic 60 Hz micro-tick,
    /// coupling <see cref="IVoxelVolume"/> sealed bulkheads, <see cref="AtmosphericWeatherEngine"/>
    /// and <see cref="DfAtmosphericWeatherEngine"/> barometric pressure fronts,
    /// <see cref="TectonicSeismicGridEngine"/> crustal strain precursors, and <see cref="CausalFluxBus"/>.
    /// Strictly 0-byte steady-state GC allocation.
    /// </summary>
    public BarometricWhistleSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        AtmosphericWeatherEngine? weather = null,
        DfAtmosphericWeatherEngine? dfWeather = null,
        TectonicSeismicGridEngine? seismicGrid = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        Span<BarometricWhistleNode> nodes = _nodes.AsSpan();

        int activeCount = 0;
        int warningCount = 0;
        int stormAlertCount = 0;
        int seismicAlertCount = 0;
        int obstructedCount = 0;
        float peakToneDb = 0.0f;
        float sumHelmholtzHz = 0.0f;
        float peakDeltaPa = 0.0f;
        float peakDraftMps = 0.0f;
        float sumEnclosureSeal = 0.0f;
        float peakStormWarning = 0.0f;
        float peakSeismicPrecursor = 0.0f;
        BarometricAlertLevel highestAlert = BarometricAlertLevel.Calm;

        for (int i = 0; i < nodes.Length; i++)
        {
            ref BarometricWhistleNode node = ref nodes[i];
            if (!node.IsActive) continue;

            activeCount++;

            // 1. Sample IVoxelVolume bulkhead seal, throat obstruction, cavity air expansion & thermal stack
            SampleVoxelBulkheadAndCavity(
                node.Position,
                node.OrificeNormal,
                _baseCavernVolumeM3[i],
                voxelVolume,
                out float enclosureSeal01,
                out bool throatObstructed,
                out float effectiveVolumeM3,
                out float voxelTempK,
                out int solidCount,
                out int airCount);

            node.EnclosureSeal01 = enclosureSeal01;
            node.IsThroatObstructed = throatObstructed;
            node.CavernVolumeM3 = effectiveVolumeM3;
            node.NearbySolidCount = solidCount;
            node.NearbyAirCount = airCount;

            // 2. Sample external atmospheric barometric pressure, wind dynamic pressure, and storm fronts
            float nominalAltitudePressurePa = ComputeAltitudePressurePa(node.Position.Y);
            SampleAtmosphereAndStorm(
                node.Position,
                node.OrificeNormal,
                nominalAltitudePressurePa,
                voxelTempK,
                weather,
                dfWeather,
                out float atmosphericPressurePa,
                out float windStagnationPa,
                out float airTempK,
                out float stormWarning01);

            node.AirTemperatureK = airTempK;
            float airDensity = Math.Clamp(
                atmosphericPressurePa / (SpecificGasConstantAir * airTempK),
                0.45f,
                2.20f);
            float speedOfSound = ComputeSpeedOfSound(airTempK);
            node.SpeedOfSoundMps = speedOfSound;

            // 3. Compute Helmholtz fundamental frequency f0 = (c / 2pi) * sqrt(A / (V * L_eff))
            float helmholtzHz = ComputeHelmholtzFrequencyHz(
                speedOfSound,
                node.OrificeAreaM2,
                effectiveVolumeM3,
                node.NeckLengthM);
            node.HelmholtzFreqHz = helmholtzHz;

            // 4. Sample TectonicSeismicGridEngine crustal pumping & CausalFluxBus strain/hydrology pressure
            SampleSeismicAndFluxPumping(
                node.Position,
                microTickIndex,
                airDensity,
                speedOfSound,
                seismicGrid,
                fluxBus,
                out float seismicCavernPumpPa,
                out float hydrologyCavernOverpressurePa,
                out float seismicPrecursor01);

            node.SeismicPrecursor01 = seismicPrecursor01;

            // 5. Apply pending surge impulses (decays gradually as weather front passes)
            float pendingImpulsePa = _pendingSurgePa[i];
            _pendingSurgePa[i] = 0.0f;
            float externalBiasPa = (_externalSurgeBiasPa[i] * MathF.Exp(-0.18f * FixedDeltaTime)) + pendingImpulsePa;
            if (MathF.Abs(externalBiasPa) < 0.05f) externalBiasPa = 0.0f;
            externalBiasPa = Math.Clamp(externalBiasPa, -MaxPressureDeltaPa, MaxPressureDeltaPa);
            _externalSurgeBiasPa[i] = externalBiasPa;

            // Thermal stack draft pressure across cavern depth (subsurface warmth vs exterior air)
            float stackTempDeltaK = Math.Clamp(voxelTempK - airTempK, -120.0f, 350.0f);
            float stackHeightM = MathF.Max(2.0f, MathF.Sqrt(effectiveVolumeM3));
            float thermalStackPressurePa = airDensity * GravityMps2 * stackHeightM * (stackTempDeltaK / MathF.Max(180.0f, voxelTempK));

            float externalPressurePa = Math.Clamp(
                atmosphericPressurePa + windStagnationPa + externalBiasPa,
                40000.0f,
                160000.0f);
            node.ExternalPressurePa = externalPressurePa;

            // Effective cavern pressure relaxes toward nominal ambient + seismic/hydrology/thermal pumping
            float cavernEquilibriumBase = float.IsFinite(node.CavernPressurePa) && node.CavernPressurePa > 10000.0f
                ? node.CavernPressurePa
                : nominalAltitudePressurePa;

            float internalPumpPa = seismicCavernPumpPa + hydrologyCavernOverpressurePa + thermalStackPressurePa;
            float effectiveCavernPressurePa = Math.Clamp(
                cavernEquilibriumBase + internalPumpPa,
                40000.0f,
                180000.0f);

            float rawDeltaPa = Math.Clamp(
                externalPressurePa - effectiveCavernPressurePa,
                -MaxPressureDeltaPa,
                MaxPressureDeltaPa);

            // 6. Orifice Bernoulli draft velocity & Strouhal vortex shedding acoustics
            float draftVelMps = 0.0f;
            float volumetricFlowM3s = 0.0f;
            float strouhalHz = 0.0f;
            float resonanceMatch01 = 0.0f;
            float toneDb = 0.0f;
            float acousticPowerW = 0.0f;

            if (!throatObstructed && MathF.Abs(rawDeltaPa) > 0.01f)
            {
                float sealConductance = 0.25f + (0.75f * enclosureSeal01);
                float absDelta = MathF.Abs(rawDeltaPa);
                float speed = OrificeDischargeCoeff * MathF.Sqrt((2.0f * absDelta) / airDensity) * sealConductance;
                speed = Math.Clamp(speed, 0.0f, MaxDraftVelocityMps);
                draftVelMps = rawDeltaPa >= 0.0f ? speed : -speed;
                volumetricFlowM3s = draftVelMps * node.OrificeAreaM2;

                // Equilibrate sealed cavern volume through the orifice via adiabatic mass conservation
                // dP/dt = (gamma * P_cav / V) * Q_vol
                float dP = (AdiabaticIndexAir * cavernEquilibriumBase / MathF.Max(1.0f, effectiveVolumeM3)) * volumetricFlowM3s * FixedDeltaTime;
                float maxStep = MathF.Abs(externalPressurePa - cavernEquilibriumBase);
                if (MathF.Abs(dP) > maxStep) dP = MathF.CopySign(maxStep, dP);
                cavernEquilibriumBase = Math.Clamp(cavernEquilibriumBase + dP, 40000.0f, 160000.0f);

                // Strouhal vortex-shedding frequency over fipple/labium edge: f_shed = St * |v| / d_edge
                strouhalHz = (StrouhalNumber * speed) / LabiumEdgeThicknessM;

                // Helmholtz resonator quality factor Q ~ 2*pi*sqrt(V / (A * L_eff)) * seal
                float diameterM = MathF.Sqrt((4.0f * node.OrificeAreaM2) / MathF.PI);
                float lEff = node.NeckLengthM + (0.85f * diameterM);
                float qFactor = Math.Clamp(
                    2.5f * MathF.Sqrt(effectiveVolumeM3 / MathF.Max(1.0e-4f, node.OrificeAreaM2 * lEff)) * (0.4f + 0.6f * enclosureSeal01),
                    2.0f,
                    65.0f);

                resonanceMatch01 = ComputeHarmonicLockIn(strouhalHz, helmholtzHz, qFactor);

                if (speed >= CriticalJetVelocityMps)
                {
                    float jetRatio = (speed - CriticalJetVelocityMps) / 14.0f;
                    float mach = speed / speedOfSound;
                    float pRms = airDensity * speed * speed * MathF.Sqrt(MathF.Max(1.0e-5f, mach)) *
                                 (0.018f + (0.145f * resonanceMatch01)) *
                                 (0.35f + (0.65f * enclosureSeal01)) *
                                 Math.Clamp(jetRatio, 0.05f, 2.5f);

                    if (float.IsFinite(pRms) && pRms > ReferenceAcousticPressurePa)
                    {
                        float rawDb = 20.0f * MathF.Log10(pRms / ReferenceAcousticPressurePa);
                        toneDb = Math.Clamp(rawDb, 0.0f, MaxToneIntensityDb);
                        acousticPowerW = (pRms * pRms / (airDensity * speedOfSound)) * (4.0f * MathF.PI);
                    }
                }
            }
            else if (throatObstructed)
            {
                // Obstructed throat seals internal cavity; slow leakage toward nominal pressure
                cavernEquilibriumBase += (nominalAltitudePressurePa - cavernEquilibriumBase) * MathF.Min(1.0f, 0.02f * FixedDeltaTime);
            }

            // Combined storm warning score includes external low-pressure front & strong draft intensity
            float surgeNorm = Math.Clamp(MathF.Abs(externalBiasPa) / 2200.0f, 0.0f, 1.0f);
            float combinedStorm01 = Math.Clamp(MathF.Max(stormWarning01, surgeNorm * 0.85f), 0.0f, 1.0f);

            node.CavernPressurePa = cavernEquilibriumBase;
            node.PressureDeltaPa = rawDeltaPa;
            node.DraftVelocityMps = draftVelMps;
            node.VolumetricFlowM3s = volumetricFlowM3s;
            node.StrouhalSheddingHz = strouhalHz;
            node.ResonanceMatch01 = resonanceMatch01;
            node.ToneIntensityDb = toneDb;
            node.AcousticPowerWatts = float.IsFinite(acousticPowerW) ? acousticPowerW : 0.0f;
            node.StormWarning01 = combinedStorm01;

            // 7. Classify BarometricAlertLevel
            BarometricAlertLevel alert = ClassifyAlertLevel(toneDb, combinedStorm01, seismicPrecursor01, rawDeltaPa);
            node.AlertLevel = alert;

            // 8. Emit CausalFluxKind.KineticShockwave when whistling exceeds warning threshold
            if (fluxBus != null &&
                !throatObstructed &&
                toneDb >= ShockwaveEmitThresholdDb &&
                microTickIndex >= _nextFluxEmitTick[i])
            {
                _nextFluxEmitTick[i] = microTickIndex + FluxEmitCooldownTicks;
                float shockMag = Math.Clamp((toneDb - ShockwaveEmitThresholdDb) / 22.0f + 0.25f, 0.25f, 4.0f);
                float shockRadius = Math.Clamp(10.0f + (toneDb - ShockwaveEmitThresholdDb) * 0.55f, 10.0f, 44.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    node.Position,
                    shockMag,
                    shockRadius,
                    microTickIndex,
                    CausalFluxKind.KineticShockwave,
                    sourcePillarId: WhistlePillarId));

                node.LastEmitTick = microTickIndex;
                _totalShockwavesEmitted++;
            }

            // 9. Aggregate snapshot telemetry
            if (throatObstructed) obstructedCount++;
            if (alert != BarometricAlertLevel.Calm) warningCount++;
            if (alert == BarometricAlertLevel.StormFront || combinedStorm01 >= 0.45f) stormAlertCount++;
            if (alert == BarometricAlertLevel.SeismicPrecursor || seismicPrecursor01 >= 0.35f) seismicAlertCount++;

            if (toneDb > peakToneDb) peakToneDb = toneDb;
            sumHelmholtzHz += helmholtzHz;
            if (MathF.Abs(rawDeltaPa) > MathF.Abs(peakDeltaPa)) peakDeltaPa = rawDeltaPa;
            if (MathF.Abs(draftVelMps) > MathF.Abs(peakDraftMps)) peakDraftMps = draftVelMps;
            sumEnclosureSeal += enclosureSeal01;
            if (combinedStorm01 > peakStormWarning) peakStormWarning = combinedStorm01;
            if (seismicPrecursor01 > peakSeismicPrecursor) peakSeismicPrecursor = seismicPrecursor01;
            if (alert > highestAlert) highestAlert = alert;
        }

        _latestSnapshot = new BarometricWhistleSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveWhistleCount = activeCount,
            WarningWhistleCount = warningCount,
            StormAlertCount = stormAlertCount,
            SeismicAlertCount = seismicAlertCount,
            ObstructedCount = obstructedCount,
            PeakToneIntensityDb = peakToneDb,
            MeanHelmholtzFreqHz = activeCount > 0 ? sumHelmholtzHz / activeCount : 0.0f,
            PeakPressureDeltaPa = peakDeltaPa,
            PeakDraftVelocityMps = peakDraftMps,
            MeanEnclosureSeal01 = activeCount > 0 ? sumEnclosureSeal / activeCount : 0.0f,
            PeakStormWarning01 = peakStormWarning,
            PeakSeismicPrecursor01 = peakSeismicPrecursor,
            NetworkAlertLevel = highestAlert,
            TotalShockwavesEmitted = _totalShockwavesEmitted
        };

        PublishDoubleBufferedSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishDoubleBufferedSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        BarometricWhistleSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeAltitudePressurePa(float worldY)
    {
        float altM = float.IsFinite(worldY) ? Math.Clamp(worldY, -500.0f, 4000.0f) : 0.0f;
        return StandardAtmosphericPressurePa * MathF.Exp(-BarometricScaleDecayPerM * altM);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeSpeedOfSound(float tempK)
    {
        float safeT = Math.Clamp(tempK, 180.0f, 1200.0f);
        return MathF.Sqrt(AdiabaticIndexAir * SpecificGasConstantAir * safeT);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeHarmholtzQResponse(float ratio, float qFactor)
    {
        float denom = 1.0f + (qFactor * (ratio - (1.0f / MathF.Max(ratio, 0.05f))) *
                                        (ratio - (1.0f / MathF.Max(ratio, 0.05f))));
        return 1.0f / MathF.Max(1.0f, denom);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeHarmonicLockIn(float sheddingHz, float fundamentalHz, float qFactor)
    {
        if (sheddingHz <= 0.1f || fundamentalHz <= 0.1f) return 0.0f;

        float best = 0.0f;
        // Fundamental plus 2nd and 3rd pipe overtones
        for (int harmonic = 1; harmonic <= 3; harmonic++)
        {
            float targetHz = fundamentalHz * harmonic;
            float ratio = sheddingHz / targetHz;
            float weight = harmonic == 1 ? 1.0f : (harmonic == 2 ? 0.82f : 0.65f);
            float response = ComputeHarmholtzQResponse(ratio, qFactor) * weight;
            if (response > best) best = response;
        }
        return Math.Clamp(best, 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static BarometricAlertLevel ClassifyAlertLevel(
        float toneDb,
        float stormWarning01,
        float seismicPrecursor01,
        float pressureDeltaPa)
    {
        float absDelta = MathF.Abs(pressureDeltaPa);
        if (toneDb >= 104.0f || absDelta >= 3200.0f)
            return BarometricAlertLevel.CriticalSurge;
        if (seismicPrecursor01 >= 0.35f)
            return BarometricAlertLevel.SeismicPrecursor;
        if (stormWarning01 >= 0.45f || (toneDb >= 82.0f && absDelta >= 900.0f))
            return BarometricAlertLevel.StormFront;
        if (toneDb >= 58.0f || absDelta >= 120.0f)
            return BarometricAlertLevel.DraftAdvisory;
        return BarometricAlertLevel.Calm;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleVoxelBulkheadAndCavity(
        Vector3 position,
        Vector3 orificeNormal,
        float baseCavernVolumeM3,
        IVoxelVolume? voxelVolume,
        out float enclosureSeal01,
        out bool isThroatObstructed,
        out float effectiveVolumeM3,
        out float cavityTempK,
        out int solidCount,
        out int airCount)
    {
        if (voxelVolume == null)
        {
            enclosureSeal01 = 0.65f;
            isThroatObstructed = false;
            effectiveVolumeM3 = baseCavernVolumeM3;
            cavityTempK = StandardAirTemperatureK;
            solidCount = 0;
            airCount = 0;
            return;
        }

        int cx = (int)MathF.Floor(position.X);
        int cy = (int)MathF.Floor(position.Y);
        int cz = (int)MathF.Floor(position.Z);

        int solids = 0;
        int airs = 0;
        int fluids = 0;
        int archWalls = 0;
        float tempSum = 0.0f;
        int tempSamples = 0;

        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    Voxel v = voxelVolume.GetVoxel(cx + dx, cy + dy, cz + dz);
                    if (v.IsAir)
                    {
                        airs++;
                    }
                    else if (v.IsFluid)
                    {
                        fluids++;
                    }
                    else if (v.IsSolid)
                    {
                        solids++;
                        if (v.IsArchitectural || MaterialRegistry.GetCategory(v.Material) is MaterialCategory.Metal
                                                                                            or MaterialCategory.IgneousIntrusiveRock
                                                                                            or MaterialCategory.MetamorphicRock)
                        {
                            archWalls++;
                        }
                    }

                    if (v.TemperatureK > 0)
                    {
                        tempSum += Math.Clamp((float)v.TemperatureK, 180.0f, 1200.0f);
                        tempSamples++;
                    }
                }
            }
        }

        // Check orifice throat and immediate exterior port along OrificeNormal
        int nx = (int)MathF.Round(orificeNormal.X);
        int ny = (int)MathF.Round(orificeNormal.Y);
        int nz = (int)MathF.Round(orificeNormal.Z);
        if (nx == 0 && ny == 0 && nz == 0) ny = 1;

        Voxel throatVoxel = voxelVolume.GetVoxel(cx, cy, cz);
        Voxel exitVoxel = voxelVolume.GetVoxel(cx + nx, cy + ny, cz + nz);

        bool throatSubmergedOrBlocked = throatVoxel.IsFluid || (throatVoxel.IsSolid && exitVoxel.IsSolid);
        bool exitSubmergedOrBlocked = exitVoxel.IsFluid || exitVoxel.IsSolid;
        isThroatObstructed = airs == 0 || (throatSubmergedOrBlocked && exitSubmergedOrBlocked) || throatVoxel.IsFluid;

        // Seal quality increases with surrounding masonry/rock bulkhead walls provided an air pocket exists
        const float totalVoxels = 125.0f;
        float wallRatio = solids / totalVoxels;
        float archBonus = (archWalls / totalVoxels) * 0.45f;
        float airPresence = Math.Clamp(airs / 24.0f, 0.0f, 1.0f);
        enclosureSeal01 = Math.Clamp((0.25f + (wallRatio * 1.15f) + archBonus) * (0.35f + 0.65f * airPresence), 0.15f, 1.0f);

        // Local connected air ratio subtly tunes effective Helmholtz cavity volume
        float cavityFactor = 0.80f + (0.45f * Math.Clamp(airs / 64.0f, 0.0f, 1.0f));
        effectiveVolumeM3 = Math.Clamp(baseCavernVolumeM3 * cavityFactor, MinCavernVolumeM3, MaxCavernVolumeM3);
        cavityTempK = tempSamples > 0 ? tempSum / tempSamples : StandardAirTemperatureK;
        solidCount = solids;
        airCount = airs;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleAtmosphereAndStorm(
        Vector3 position,
        Vector3 orificeNormal,
        float nominalAltitudePressurePa,
        float fallbackTempK,
        AtmosphericWeatherEngine? weather,
        DfAtmosphericWeatherEngine? dfWeather,
        out float atmosphericPressurePa,
        out float windStagnationPa,
        out float airTempK,
        out float stormWarning01)
    {
        atmosphericPressurePa = nominalAltitudePressurePa;
        windStagnationPa = 0.0f;
        airTempK = fallbackTempK;
        stormWarning01 = 0.0f;

        if (weather != null)
        {
            int wx = Math.Clamp((int)MathF.Floor(position.X / AtmosphericWeatherEngine.CellWidthM) + (weather.DimX / 2), 0, weather.DimX - 1);
            int wy = Math.Clamp((int)MathF.Floor(MathF.Max(0.0f, position.Y) / AtmosphericWeatherEngine.CellHeightM), 0, weather.DimY - 1);
            int wz = Math.Clamp((int)MathF.Floor(position.Z / AtmosphericWeatherEngine.CellWidthM) + (weather.DimZ / 2), 0, weather.DimZ - 1);

            ref readonly AtmosphericCellState cell = ref weather.GetCell(wx, wy, wz);
            if (float.IsFinite(cell.PressureHPa) && cell.PressureHPa > 200.0f)
            {
                atmosphericPressurePa = cell.PressureHPa * 100.0f;
            }

            if (float.IsFinite(cell.TemperatureKelvin) && cell.TemperatureKelvin > 150.0f)
            {
                airTempK = Math.Clamp(cell.TemperatureKelvin, 180.0f, 1200.0f);
            }

            Vector3 wind = SanitizeVector(cell.WindVelocity, Vector3.Zero);
            float windSpeedSq = wind.LengthSquared();
            if (windSpeedSq > 0.001f)
            {
                float windSpeed = MathF.Sqrt(windSpeedSq);
                float alignment = MathF.Abs(Vector3.Dot(wind / windSpeed, orificeNormal));
                float dynamicQ = 0.5f * AtmosphericWeatherEngine.AirDensityKgM3 * windSpeedSq;
                windStagnationPa = dynamicQ * Math.Clamp(0.25f + (0.75f * alignment), 0.25f, 1.0f);
            }

            float pressureDropPa = MathF.Max(0.0f, nominalAltitudePressurePa - atmosphericPressurePa);
            float stormFromPressure = Math.Clamp(pressureDropPa / 2400.0f, 0.0f, 1.0f);
            float stormFromWind = Math.Clamp(MathF.Sqrt(windSpeedSq) / 28.0f, 0.0f, 1.0f);
            float stormFromPrecip = float.IsFinite(cell.PrecipitationRateMmHr)
                ? Math.Clamp(cell.PrecipitationRateMmHr / 40.0f, 0.0f, 1.0f)
                : 0.0f;
            stormWarning01 = Math.Clamp(MathF.Max(stormFromPressure, (stormFromWind * 0.65f) + (stormFromPrecip * 0.45f)), 0.0f, 1.0f);
        }

        if (dfWeather != null && dfWeather.Width > 0 && dfWeather.Length > 0)
        {
            int dx = Math.Clamp((int)MathF.Floor(position.X / AtmosphericWeatherEngine.CellWidthM) + (dfWeather.Width / 2), 0, dfWeather.Width - 1);
            int dz = Math.Clamp((int)MathF.Floor(position.Z / AtmosphericWeatherEngine.CellWidthM) + (dfWeather.Length / 2), 0, dfWeather.Length - 1);

            ref readonly DfAtmosphericCell dfCell = ref dfWeather.GetCell(dx, dz);
            float dfWindSq = (dfCell.WindSpeedX * dfCell.WindSpeedX) + (dfCell.WindSpeedZ * dfCell.WindSpeedZ);
            if (float.IsFinite(dfWindSq) && dfWindSq > 0.001f)
            {
                windStagnationPa = MathF.Max(windStagnationPa, 0.5f * AtmosphericWeatherEngine.AirDensityKgM3 * dfWindSq * 0.5f);
            }

            if (dfCell.Precipitation != DfPrecipitationType.None)
            {
                float intensity = float.IsFinite(dfCell.PrecipitationIntensity)
                    ? Math.Clamp(dfCell.PrecipitationIntensity, 0.0f, 1.0f)
                    : 0.0f;
                float dfDropPa = intensity * 650.0f;
                atmosphericPressurePa = Math.Clamp(atmosphericPressurePa - dfDropPa, 40000.0f, 160000.0f);
                stormWarning01 = Math.Clamp(MathF.Max(stormWarning01, intensity * 0.80f), 0.0f, 1.0f);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleSeismicAndFluxPumping(
        Vector3 position,
        ulong microTickIndex,
        float airDensity,
        float speedOfSound,
        TectonicSeismicGridEngine? seismicGrid,
        CausalFluxBus? fluxBus,
        out float seismicCavernPumpPa,
        out float hydrologyCavernOverpressurePa,
        out float seismicPrecursor01)
    {
        seismicCavernPumpPa = 0.0f;
        hydrologyCavernOverpressurePa = 0.0f;
        seismicPrecursor01 = 0.0f;

        if (seismicGrid != null)
        {
            seismicGrid.WorldToGrid(position, out int gx, out int gz);
            ref readonly CrustalStressCell cell = ref seismicGrid.GetCell(gx, gz);
            float accelMs2 = seismicGrid.SampleGroundAcceleration(position);

            float waveVel = float.IsFinite(cell.WaveVelocity) ? cell.WaveVelocity : 0.0f;
            float shearRatio = float.IsFinite(cell.ShearStressPa)
                ? Math.Clamp(cell.ShearStressPa / TectonicSeismicGridEngine.DefaultRockFractureThresholdPa, 0.0f, 2.0f)
                : 0.0f;
            float accelRatio = float.IsFinite(accelMs2) ? Math.Clamp(accelMs2 / 12.0f, 0.0f, 2.0f) : 0.0f;

            // Acoustic piston pumping: deltaP = rho * c * v_ground + crustal micro-fracture degassing
            float pistonPa = airDensity * speedOfSound * waveVel * 0.45f;
            float crustalDegassingPa = shearRatio * 480.0f;
            seismicCavernPumpPa = Math.Clamp(pistonPa + crustalDegassingPa, -MaxPressureDeltaPa, MaxPressureDeltaPa);

            seismicPrecursor01 = Math.Clamp(
                (shearRatio * 0.65f) + (MathF.Abs(waveVel) * 0.35f) + (accelRatio * 0.35f),
                0.0f,
                1.0f);
        }

        if (fluxBus != null && fluxBus.ActiveCount > 0)
        {
            float busSeismic = fluxBus.Sample(position, CausalFluxKind.SeismicStrain, microTickIndex);
            float busHydro = fluxBus.Sample(position, CausalFluxKind.HydrologyPressure, microTickIndex);

            if (float.IsFinite(busSeismic) && busSeismic > 0.0f)
            {
                seismicCavernPumpPa = Math.Clamp(
                    seismicCavernPumpPa + (busSeismic * 650.0f),
                    -MaxPressureDeltaPa,
                    MaxPressureDeltaPa);
                seismicPrecursor01 = Math.Clamp(seismicPrecursor01 + (busSeismic * 0.40f), 0.0f, 1.0f);
            }

            if (float.IsFinite(busHydro) && busHydro > 0.0f)
            {
                hydrologyCavernOverpressurePa = Math.Clamp(busHydro * 850.0f, 0.0f, MaxPressureDeltaPa);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeVector(Vector3 v, Vector3 fallback) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) ? v : fallback;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeNormal(Vector3 v)
    {
        if (!float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z))
        {
            return Vector3.UnitY;
        }
        float lenSq = v.LengthSquared();
        return lenSq > 1.0e-6f ? v / MathF.Sqrt(lenSq) : Vector3.UnitY;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SanitizeClamp(float val, float min, float max, float fallback) =>
        float.IsFinite(val) ? Math.Clamp(val, min, max) : fallback;
}
