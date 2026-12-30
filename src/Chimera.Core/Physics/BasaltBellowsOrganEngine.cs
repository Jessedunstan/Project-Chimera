using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Tuned dwarven basalt reed &amp; flue pipe stop ranks mounted onto an organ windchest.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
[Flags]
public enum BasaltOrganStopRank : byte
{
    None = 0,
    SubBassBourdon16 = 1 << 0,
    PrincipalDiapason8 = 1 << 1,
    ForgeOctave4 = 1 << 2,
    QuicksilverTwelfth = 1 << 3,
    EmberFifteenth2 = 1 << 4,
    AllStops = SubBassBourdon16 | PrincipalDiapason8 | ForgeOctave4 | QuicksilverTwelfth | EmberFifteenth2
}

/// <summary>
/// Semantic dwarven chord voicing &amp; cavern signal chorus mode for a <see cref="BasaltBellowsOrganNode"/>.
/// </summary>
public enum BasaltOrganChordMode : byte
{
    Dormant = 0,
    ForgeDraftChorus = 1,
    BeastWardingBass = 2,
    CavernSignalFanfare = 3,
    MagmaSurgeHymn = 4
}

/// <summary>
/// Operational thermodynamic and acoustic regime of a <see cref="BasaltBellowsOrganNode"/>.
/// </summary>
public enum BasaltOrganOperationalState : byte
{
    Silent = 0,
    DrawingDraft = 1,
    WindchestPressurized = 2,
    SoundingChorus = 3,
    BeastWarding = 4,
    OverpressureVenting = 5,
    ChokedOrFlooded = 6
}

/// <summary>
/// Unmanaged cavern acoustic signal chorus arc linking two harmonizing <see cref="BasaltBellowsOrganNode"/>s.
/// Pure C#, 4-byte packed for zero-GC contiguous snapshot transport.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltSignalChorusLink
{
    public uint SourceOrganId;
    public uint TargetOrganId;
    public Vector3 Origin;
    public Vector3 TerminalPoint;
    public float ResonanceClarity01;
    public float ChorusAmplitudeDb;
    public float SpanMeters;
    public float PhaseOffsetRad;
    public byte IsActive;
    public byte IsRockOccluded;
    public ushort Reserved;

    /// <summary>True when solid cavern stone lies along the direct inter-organ chord path.</summary>
    public readonly bool HasRockOcclusion => IsRockOccluded != 0;
}

/// <summary>
/// Unmanaged dwarven basalt bellows organ, volcanic updraft windchest, and tuned reed pipe rank state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="BasaltBellowsOrganEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltBellowsOrganNode
{
    public uint OrganId;
    public Vector3 Position;
    public float FacingYawRad;
    public float BellowsVolumeM3;
    public float BellowsCapacityM3;
    public float BellowsStrokePhaseRad;
    public float BellowsCompression01;
    public float WindchestPressurePa;
    public float TargetWindPressurePa;
    public float MassAirflowKgPerSec;
    public float MagmaDraftTempK;
    public float MagmaUpdraftVelocityMps;
    public float ThermalDraftCoupling01;
    public float ManualPumpDrive01;
    public float FundamentalFreqHz;
    public float AcousticPowerWatts;
    public float SoundPressureLevelDb;
    public float HarmonicRichness01;
    public float BeastWardImpulseNs;
    public float TotalBeastWardImpulseNs;
    public float ForgeDraftBoost01;
    public float CavernSignalRangeMeters;
    public float ChordPulseTimerSec;
    public float ChordPulseIntensity01;
    public float ReedVibrationAmplitude01;
    public int CoupledVoxelsCount;
    public int CoupledChorusLinks;
    public BasaltOrganStopRank EnabledStops;
    public BasaltOrganChordMode ChordMode;
    public BasaltOrganOperationalState OperationalState;
    public byte IsActive;
    public byte HasMagmaVentNearby;
    public byte IsWindchestSealed;
    public byte IsFloodedOrChoked;
    public ushort Reserved;

    /// <summary>Windchest magma-draft temperature in Celsius.</summary>
    public readonly float MagmaDraftTempC => SimulationConstants.KelvinToCelsius(MagmaDraftTempK);

    /// <summary>True when windchest pressure sustains audible reed-pipe resonance.</summary>
    public readonly bool IsSounding =>
        IsActive != 0 &&
        IsFloodedOrChoked == 0 &&
        EnabledStops != BasaltOrganStopRank.None &&
        WindchestPressurePa >= BasaltBellowsOrganEngine.MinSoundingPressurePa;

    /// <summary>True when sub-bass reed vibrations are actively projecting beast-warding deterrence.</summary>
    public readonly bool IsBeastWarding =>
        OperationalState == BasaltOrganOperationalState.BeastWarding ||
        BeastWardImpulseNs > 0.05f;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="BasaltBellowsOrganEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltBellowsOrganSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveOrganCount;
    public int SoundingOrganCount;
    public int BeastWardingCount;
    public int ActiveChorusLinkCount;
    public float MeanWindchestPressurePa;
    public float MeanMagmaDraftTempK;
    public float PeakSoundLevelDb;
    public float TotalAcousticPowerWatts;
    public float TotalBeastWardImpulseNs;
    public float GlobalChorusPhaseRad;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class BasaltBellowsOrganSnapshot
{
    public bool Initialized;
    public BasaltBellowsOrganSnapshotFrame Frame;
    public readonly BasaltBellowsOrganNode[] Organs =
        new BasaltBellowsOrganNode[BasaltBellowsOrganEngine.MaxOrgans];
    public readonly BasaltSignalChorusLink[] ChorusLinks =
        new BasaltSignalChorusLink[BasaltBellowsOrganEngine.MaxChorusLinks];
    public int OrganCount;
    public int ChorusLinkCount;

    public void CopyFrom(
        in BasaltBellowsOrganSnapshotFrame frame,
        ReadOnlySpan<BasaltBellowsOrganNode> sourceOrgans,
        ReadOnlySpan<BasaltSignalChorusLink> sourceLinks)
    {
        Initialized = true;
        Frame = frame;

        int oCount = Math.Min(sourceOrgans.Length, Organs.Length);
        sourceOrgans.Slice(0, oCount).CopyTo(Organs);
        OrganCount = oCount;

        int lCount = Math.Min(sourceLinks.Length, ChorusLinks.Length);
        sourceLinks.Slice(0, lCount).CopyTo(ChorusLinks);
        ChorusLinkCount = lCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Basalt Bellows Organ, Magma-Draft Reed Pipe &amp; Cavern Signal Chorus engine.
/// Models volcanic stack-effect updraft windchests, pleated bellows pressure/volume continuity,
/// thermally tuned basalt reed pipe harmonic stop ranks, forge-draft cadences, beast-warding bass
/// shockwaves, and inter-organ cavern signal choruses coupled to <see cref="VoxelWorld"/>,
/// <see cref="VolumetricAcousticWaveEngine"/>, <see cref="UnifiedPotentialField"/>, and
/// <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class BasaltBellowsOrganEngine
{
    public const int MaxOrgans = 16;
    public const int MaxChorusLinks = 32;
    public const int PipesPerOrgan = 7;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float AmbientCavernTempK = 293.15f;
    public const float MagmaDraftReferenceTempK = 980.0f;
    public const float MaxMagmaDraftTempK = 1480.0f;
    public const float AtmosphericPressurePa = 101325.0f;
    public const float DefaultBellowsCapacityM3 = 1.60f;
    public const float MinSoundingPressurePa = 180.0f;
    public const float ReliefValvePressurePa = 2650.0f;
    public const float MaxWindchestPressurePa = 3400.0f;

    public const float DefaultFundamentalHz = 110.0f;
    public const float MinFundamentalHz = 41.20f;
    public const float MaxFundamentalHz = 220.0f;
    public const float DefaultSignalRangeMeters = 26.0f;
    public const float MinSignalRangeMeters = 8.0f;
    public const float MaxSignalRangeMeters = 64.0f;
    public const float ChorusCycleSeconds = 12.0f;

    public const BasaltOrganStopRank DefaultStops =
        BasaltOrganStopRank.SubBassBourdon16 |
        BasaltOrganStopRank.PrincipalDiapason8 |
        BasaltOrganStopRank.ForgeOctave4;

    private const float GravityMps2 = 9.81f;
    private const float ChimneyEffectiveHeightM = 4.5f;
    private const float AirGasConstantJPerKgK = 287.05f;
    private const float PolytropicGamma = 1.4f;
    private const float ReedAcousticEfficiency = 0.032f;
    private const float AcousticReferencePowerWatts = 1.0e-12f;
    private const float SpeedOfSoundRefMps = 331.3f;
    private const int DraftSampleSlotCount = 6;
    private const byte FluxSourcePillarId = 14;

    private readonly BasaltBellowsOrganNode[] _organs = new BasaltBellowsOrganNode[MaxOrgans];
    private readonly BasaltSignalChorusLink[] _chorusLinks = new BasaltSignalChorusLink[MaxChorusLinks];
    private int _organCount;
    private int _chorusLinkCount;
    private uint _nextOrganId = 1u;
    private float _globalChorusPhaseOffsetRad;
    private BasaltBellowsOrganSnapshotFrame _latestFrame;

    private readonly BasaltBellowsOrganSnapshot _backBufferA = new();
    private readonly BasaltBellowsOrganSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<BasaltBellowsOrganSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private VolumetricAcousticWaveEngine? _acousticEngine;
    private Vector3 _acousticGridAnchorWorld;

    public BasaltBellowsOrganEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<BasaltBellowsOrganSnapshot>(_backBufferA);
    }

    public int OrganCount => _organCount;
    public int ChorusLinkCount => _chorusLinkCount;
    public float GlobalChorusPhaseOffsetRad => _globalChorusPhaseOffsetRad;
    public Vector3 AcousticGridAnchorWorld => _acousticGridAnchorWorld;
    public ref readonly BasaltBellowsOrganSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<BasaltBellowsOrganNode> Organs => _organs.AsSpan(0, _organCount);
    public ReadOnlySpan<BasaltSignalChorusLink> ChorusLinks => _chorusLinks.AsSpan(0, _chorusLinkCount);
    public DoubleBufferedSnapshot<BasaltBellowsOrganSnapshot> SnapshotBuffer => _snapshotBuffer;

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void AttachAcousticEngine(
        VolumetricAcousticWaveEngine? acousticEngine,
        Vector3 gridAnchorWorld = default)
    {
        _acousticEngine = acousticEngine;
        if (IsFiniteVector(gridAnchorWorld))
        {
            _acousticGridAnchorWorld = gridAnchorWorld;
        }
    }

    public void SetAcousticGridAnchor(Vector3 gridAnchorWorld)
    {
        if (IsFiniteVector(gridAnchorWorld))
        {
            _acousticGridAnchorWorld = gridAnchorWorld;
        }
    }

    public void Reset()
    {
        Array.Clear(_organs, 0, _organs.Length);
        Array.Clear(_chorusLinks, 0, _chorusLinks.Length);
        _organCount = 0;
        _chorusLinkCount = 0;
        _nextOrganId = 1u;
        _globalChorusPhaseOffsetRad = 0.0f;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<BasaltBellowsOrganNode>.Empty,
            ReadOnlySpan<BasaltSignalChorusLink>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<BasaltBellowsOrganNode>.Empty,
            ReadOnlySpan<BasaltSignalChorusLink>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterOrgan(
        Vector3 position,
        float facingYawRad = 0.0f,
        float fundamentalFreqHz = DefaultFundamentalHz,
        BasaltOrganStopRank enabledStops = DefaultStops,
        BasaltOrganChordMode chordMode = BasaltOrganChordMode.ForgeDraftChorus,
        float initialPressurePa = 920.0f,
        float signalRangeMeters = DefaultSignalRangeMeters)
    {
        if (_organCount >= MaxOrgans) return 0u;
        if (!IsFiniteVector(position)) return 0u;

        float safeYaw = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f;
        float safeFreq = float.IsFinite(fundamentalFreqHz)
            ? Math.Clamp(fundamentalFreqHz, MinFundamentalHz, MaxFundamentalHz)
            : DefaultFundamentalHz;
        float safePressure = float.IsFinite(initialPressurePa)
            ? Math.Clamp(initialPressurePa, 0.0f, MaxWindchestPressurePa)
            : 920.0f;
        float safeRange = float.IsFinite(signalRangeMeters)
            ? Math.Clamp(signalRangeMeters, MinSignalRangeMeters, MaxSignalRangeMeters)
            : DefaultSignalRangeMeters;

        uint id = _nextOrganId++;
        ref BasaltBellowsOrganNode organ = ref _organs[_organCount];
        organ = new BasaltBellowsOrganNode
        {
            OrganId = id,
            Position = position,
            FacingYawRad = safeYaw,
            BellowsVolumeM3 = DefaultBellowsCapacityM3 * 0.72f,
            BellowsCapacityM3 = DefaultBellowsCapacityM3,
            BellowsStrokePhaseRad = (id * 0.95f) % MathF.Tau,
            BellowsCompression01 = 0.50f,
            WindchestPressurePa = safePressure,
            TargetWindPressurePa = safePressure,
            MassAirflowKgPerSec = 0.0f,
            MagmaDraftTempK = AmbientCavernTempK + 85.0f,
            MagmaUpdraftVelocityMps = 1.8f,
            ThermalDraftCoupling01 = 0.35f,
            ManualPumpDrive01 = 0.45f,
            FundamentalFreqHz = safeFreq,
            AcousticPowerWatts = 0.0f,
            SoundPressureLevelDb = 0.0f,
            HarmonicRichness01 = ComputeStopHarmonicRichness(enabledStops),
            BeastWardImpulseNs = 0.0f,
            TotalBeastWardImpulseNs = 0.0f,
            ForgeDraftBoost01 = 0.0f,
            CavernSignalRangeMeters = safeRange,
            ChordPulseTimerSec = chordMode != BasaltOrganChordMode.Dormant ? 4.0f : 0.0f,
            ChordPulseIntensity01 = chordMode != BasaltOrganChordMode.Dormant ? 0.65f : 0.0f,
            ReedVibrationAmplitude01 = 0.0f,
            CoupledVoxelsCount = 0,
            CoupledChorusLinks = 0,
            EnabledStops = enabledStops,
            ChordMode = chordMode,
            OperationalState = safePressure >= MinSoundingPressurePa
                ? BasaltOrganOperationalState.WindchestPressurized
                : BasaltOrganOperationalState.DrawingDraft,
            IsActive = 1,
            HasMagmaVentNearby = 0,
            IsWindchestSealed = 1,
            IsFloodedOrChoked = 0,
            Reserved = 0
        };

        _organCount++;
        return id;
    }

    public bool SetPipeStops(uint organId, BasaltOrganStopRank stops)
    {
        int idx = FindOrganIndex(organId);
        if (idx < 0) return false;

        _organs[idx].EnabledStops = stops;
        _organs[idx].HarmonicRichness01 = ComputeStopHarmonicRichness(stops);
        return true;
    }

    public bool TriggerChord(
        uint organId,
        BasaltOrganChordMode chordMode,
        float intensity01 = 1.0f,
        float durationSec = 6.0f)
    {
        if (!float.IsFinite(intensity01) || !float.IsFinite(durationSec)) return false;
        int idx = FindOrganIndex(organId);
        if (idx < 0) return false;

        ref BasaltBellowsOrganNode organ = ref _organs[idx];
        organ.ChordMode = chordMode;

        if (chordMode == BasaltOrganChordMode.Dormant)
        {
            organ.ChordPulseTimerSec = 0.0f;
            organ.ChordPulseIntensity01 = 0.0f;
            return true;
        }

        float clampedIntensity = Math.Clamp(intensity01, 0.10f, 1.0f);
        float clampedDuration = Math.Clamp(durationSec, 0.5f, 30.0f);
        organ.ChordPulseTimerSec = clampedDuration;
        organ.ChordPulseIntensity01 = clampedIntensity;

        // Ensure an appropriate harmonic stop rank is opened for the requested chord
        if (organ.EnabledStops == BasaltOrganStopRank.None)
        {
            organ.EnabledStops = chordMode switch
            {
                BasaltOrganChordMode.BeastWardingBass =>
                    BasaltOrganStopRank.SubBassBourdon16 | BasaltOrganStopRank.PrincipalDiapason8,
                BasaltOrganChordMode.CavernSignalFanfare =>
                    BasaltOrganStopRank.PrincipalDiapason8 | BasaltOrganStopRank.QuicksilverTwelfth | BasaltOrganStopRank.EmberFifteenth2,
                BasaltOrganChordMode.MagmaSurgeHymn => BasaltOrganStopRank.AllStops,
                _ => DefaultStops
            };
            organ.HarmonicRichness01 = ComputeStopHarmonicRichness(organ.EnabledStops);
        }

        // Immediate pneumatic bellows surge from windchest reserve
        organ.WindchestPressurePa = Math.Clamp(
            organ.WindchestPressurePa + (520.0f * clampedIntensity),
            0.0f,
            MaxWindchestPressurePa);
        return true;
    }

    public bool SetManualBellowsDrive(uint organId, float drive01)
    {
        if (!float.IsFinite(drive01)) return false;
        int idx = FindOrganIndex(organId);
        if (idx < 0) return false;

        _organs[idx].ManualPumpDrive01 = Math.Clamp(drive01, 0.0f, 1.0f);
        return true;
    }

    public bool TuneOrganPitch(uint organId, float fundamentalFreqHz)
    {
        if (!float.IsFinite(fundamentalFreqHz)) return false;
        int idx = FindOrganIndex(organId);
        if (idx < 0) return false;

        _organs[idx].FundamentalFreqHz = Math.Clamp(fundamentalFreqHz, MinFundamentalHz, MaxFundamentalHz);
        return true;
    }

    public bool TryGetOrgan(uint organId, out BasaltBellowsOrganNode organ)
    {
        int idx = FindOrganIndex(organId);
        if (idx < 0)
        {
            organ = default;
            return false;
        }

        organ = _organs[idx];
        return true;
    }

    private int FindOrganIndex(uint organId)
    {
        for (int i = 0; i < _organCount; i++)
        {
            if (_organs[i].OrganId == organId) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Analytical Reed-Pipe & Magma Stack-Effect Acoustics
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeChorusPhase(ulong microTickIndex, float phaseOffsetRad)
    {
        double elapsedSec = microTickIndex * (double)FixedDeltaTime;
        double raw = (elapsedSec * (Math.PI * 2.0 / ChorusCycleSeconds)) + phaseOffsetRad;
        double wrapped = raw % (Math.PI * 2.0);
        if (wrapped < 0.0) wrapped += Math.PI * 2.0;
        return (float)wrapped;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeAirDensityKgM3(float tempKelvin)
    {
        float safeT = Math.Clamp(float.IsFinite(tempKelvin) ? tempKelvin : AmbientCavernTempK, 220.0f, MaxMagmaDraftTempK);
        return AtmosphericPressurePa / (AirGasConstantJPerKgK * safeT);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeSpeedOfSoundMps(float tempKelvin)
    {
        float safeT = Math.Clamp(float.IsFinite(tempKelvin) ? tempKelvin : AmbientCavernTempK, 220.0f, MaxMagmaDraftTempK);
        return SpeedOfSoundRefMps * MathF.Sqrt(safeT / 273.15f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeStackUpdraftVelocityMps(float draftTempK, float ambientTempK = AmbientCavernTempK)
    {
        if (!float.IsFinite(draftTempK) || !float.IsFinite(ambientTempK)) return 0.0f;
        float safeDraft = Math.Clamp(draftTempK, ambientTempK, MaxMagmaDraftTempK);
        float deltaT = MathF.Max(0.0f, safeDraft - ambientTempK);
        if (deltaT <= 0.1f) return 0.0f;
        return MathF.Sqrt((2.0f * GravityMps2 * ChimneyEffectiveHeightM * deltaT) / safeDraft);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeStopOrificeAreaM2(BasaltOrganStopRank stops)
    {
        if (stops == BasaltOrganStopRank.None) return 0.0004f; // minor windchest bleed

        float area = 0.0f;
        if ((stops & BasaltOrganStopRank.SubBassBourdon16) != 0) area += 0.0052f;
        if ((stops & BasaltOrganStopRank.PrincipalDiapason8) != 0) area += 0.0038f;
        if ((stops & BasaltOrganStopRank.ForgeOctave4) != 0) area += 0.0026f;
        if ((stops & BasaltOrganStopRank.QuicksilverTwelfth) != 0) area += 0.0019f;
        if ((stops & BasaltOrganStopRank.EmberFifteenth2) != 0) area += 0.0014f;
        return area;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeStopHarmonicRichness(BasaltOrganStopRank stops)
    {
        if (stops == BasaltOrganStopRank.None) return 0.0f;
        int activeRanks = 0;
        if ((stops & BasaltOrganStopRank.SubBassBourdon16) != 0) activeRanks++;
        if ((stops & BasaltOrganStopRank.PrincipalDiapason8) != 0) activeRanks++;
        if ((stops & BasaltOrganStopRank.ForgeOctave4) != 0) activeRanks++;
        if ((stops & BasaltOrganStopRank.QuicksilverTwelfth) != 0) activeRanks++;
        if ((stops & BasaltOrganStopRank.EmberFifteenth2) != 0) activeRanks++;
        return Math.Clamp(activeRanks / 5.0f, 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputePipeEffectiveFrequencyHz(float baseFundamentalHz, float draftTempK, BasaltOrganStopRank stops)
    {
        float thermalRatio = ComputeSpeedOfSoundMps(draftTempK) / ComputeSpeedOfSoundMps(AmbientCavernTempK);
        float pitchScale = 1.0f;
        if ((stops & BasaltOrganStopRank.SubBassBourdon16) != 0 &&
            (stops & BasaltOrganStopRank.PrincipalDiapason8) == 0)
        {
            pitchScale = 0.5f;
        }
        else if ((stops & BasaltOrganStopRank.EmberFifteenth2) != 0 &&
                 (stops & BasaltOrganStopRank.SubBassBourdon16) == 0 &&
                 (stops & BasaltOrganStopRank.PrincipalDiapason8) == 0)
        {
            pitchScale = 4.0f;
        }

        return Math.Clamp(baseFundamentalHz * pitchScale * thermalRatio, 20.0f, 880.0f);
    }

    // ------------------------------------------------------------------------
    // 60 Hz Simulation Entry Points
    // ------------------------------------------------------------------------

    public void UpdateSimulation(
        ulong tickIndex,
        float deltaTime,
        VoxelWorld? voxelWorld = null,
        UnifiedPotentialField? unifiedField = null,
        VolumetricAcousticWaveEngine? acousticEngine = null,
        CausalFluxBus? fluxBus = null)
    {
        // Law I: fixed 60Hz deterministic tick cadence regardless of caller frame jitter
        _ = float.IsFinite(deltaTime) ? deltaTime : FixedDeltaTime;
        Step(tickIndex, voxelWorld, unifiedField, acousticEngine, fluxBus);
    }

    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld = null,
        UnifiedPotentialField? unifiedField = null,
        VolumetricAcousticWaveEngine? acousticEngine = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;
        acousticEngine ??= _acousticEngine;

        float globalChorusPhaseRad = ComputeChorusPhase(microTickIndex, _globalChorusPhaseOffsetRad);
        Span<BasaltBellowsOrganNode> organs = _organs.AsSpan(0, _organCount);

        // Pass 1: Sample magma-vent thermal draft, bellows continuity, windchest pressure, and reed excitation
        for (int i = 0; i < organs.Length; i++)
        {
            ref BasaltBellowsOrganNode organ = ref organs[i];
            if (organ.IsActive == 0) continue;

            organ.CoupledVoxelsCount = 0;
            organ.CoupledChorusLinks = 0;

            float sampledPeakTempK = AmbientCavernTempK;
            float sampledHeatWeightedSum = 0.0f;
            float sampledWeightSum = 0.0f;
            bool magmaNearby = false;
            bool floodedIntake = false;
            bool sealedBasaltBase = false;

            if (voxelWorld != null)
            {
                int bx = (int)MathF.Floor(organ.Position.X);
                int by = (int)MathF.Floor(organ.Position.Y);
                int bz = (int)MathF.Floor(organ.Position.Z);

                // Sample hearth plinth directly beneath windchest
                Voxel baseVoxel = voxelWorld.GetVoxel(bx, by - 1, bz);
                organ.CoupledVoxelsCount++;
                if (baseVoxel.IsSolid)
                {
                    MaterialCategory cat = MaterialRegistry.GetCategory(baseVoxel.Material);
                    sealedBasaltBase =
                        cat == MaterialCategory.IgneousExtrusiveRock ||
                        cat == MaterialCategory.IgneousIntrusiveRock ||
                        cat == MaterialCategory.MetamorphicRock ||
                        cat == MaterialCategory.Metal;
                }
                if (baseVoxel.IsFluid && baseVoxel.Material != MaterialId.LiquidMagma)
                {
                    floodedIntake = true;
                }

                // Sample 6 deterministic radial/sub-floor slots for magma vents, heated basalt, or flooding water
                uint slotMix = (uint)(microTickIndex + (ulong)(organ.OrganId * 11U));
                for (int s = 0; s < DraftSampleSlotCount; s++)
                {
                    GetDeterministicSampleOffset((int)((slotMix + (uint)s) & 7U), 2, out int ox, out int oz);
                    int sy = by - 2 + (s % 3);
                    Voxel v = voxelWorld.GetVoxel(bx + ox, sy, bz + oz);
                    organ.CoupledVoxelsCount++;

                    float vTempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                    if (v.Material == MaterialId.LiquidMagma)
                    {
                        magmaNearby = true;
                        vTempK = MathF.Max(vTempK, MagmaDraftReferenceTempK + 260.0f);
                    }
                    else if (v.IsFluid && v.FluidDepth1To7 >= 4)
                    {
                        floodedIntake = true;
                    }

                    if (vTempK > sampledPeakTempK) sampledPeakTempK = vTempK;
                    sampledHeatWeightedSum += vTempK;
                    sampledWeightSum += 1.0f;
                }
            }

            if (unifiedField != null)
            {
                int bx = (int)MathF.Floor(organ.Position.X);
                int by = (int)MathF.Floor(organ.Position.Y);
                int bz = (int)MathF.Floor(organ.Position.Z);

                for (int s = 0; s < 4; s++)
                {
                    GetDeterministicSampleOffset(s * 2, 2, out int ox, out int oz);
                    if (unifiedField.TryGetCell(bx + ox, by - 1, bz + oz, out UnifiedCellState cell))
                    {
                        organ.CoupledVoxelsCount++;
                        float cellTempK = float.IsFinite(cell.TemperatureKelvin)
                            ? Math.Clamp(cell.TemperatureKelvin, 220.0f, MaxMagmaDraftTempK)
                            : AmbientCavernTempK;
                        float enthalpyBoost = float.IsFinite(cell.ThermalEnthalpyJ) && cell.ThermalEnthalpyJ > 0.0f
                            ? MathF.Min(420.0f, cell.ThermalEnthalpyJ * 0.00025f)
                            : 0.0f;
                        float effectiveTempK = MathF.Min(MaxMagmaDraftTempK, cellTempK + enthalpyBoost);
                        if (effectiveTempK >= 650.0f) magmaNearby = true;
                        if (effectiveTempK > sampledPeakTempK) sampledPeakTempK = effectiveTempK;
                        sampledHeatWeightedSum += effectiveTempK;
                        sampledWeightSum += 1.0f;

                        if (float.IsFinite(cell.WaterMassKg) && cell.WaterMassKg > 450.0f)
                        {
                            floodedIntake = true;
                        }
                    }
                }
            }

            float fluxThermalBoostK = 0.0f;
            if (fluxBus != null)
            {
                float thermalFlux = fluxBus.Sample(organ.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    fluxThermalBoostK = MathF.Min(320.0f, thermalFlux * 42.0f);
                    if (fluxThermalBoostK > 140.0f) magmaNearby = true;
                }
            }

            float meanSampleTempK = sampledWeightSum > 0.0f
                ? sampledHeatWeightedSum / sampledWeightSum
                : AmbientCavernTempK + 65.0f;
            float targetDraftTempK = Math.Clamp(
                MathF.Max(meanSampleTempK, sampledPeakTempK * 0.68f) + fluxThermalBoostK,
                AmbientCavernTempK,
                MaxMagmaDraftTempK);

            organ.MagmaDraftTempK += (targetDraftTempK - organ.MagmaDraftTempK) * 0.12f;
            organ.HasMagmaVentNearby = magmaNearby ? (byte)1 : (byte)0;
            organ.IsWindchestSealed = (sealedBasaltBase || voxelWorld == null) ? (byte)1 : (byte)0;
            organ.IsFloodedOrChoked = floodedIntake ? (byte)1 : (byte)0;

            float updraftMps = floodedIntake
                ? 0.0f
                : ComputeStackUpdraftVelocityMps(organ.MagmaDraftTempK, AmbientCavernTempK);
            organ.MagmaUpdraftVelocityMps = updraftMps;
            organ.ThermalDraftCoupling01 = Math.Clamp(updraftMps / 12.0f, 0.0f, 1.0f);

            // Advance chord pulse timer
            if (organ.ChordPulseTimerSec > 0.0f)
            {
                organ.ChordPulseTimerSec = MathF.Max(0.0f, organ.ChordPulseTimerSec - FixedDeltaTime);
                if (organ.ChordPulseTimerSec <= 0.0f)
                {
                    organ.ChordPulseIntensity01 *= 0.85f;
                    if (organ.ChordPulseIntensity01 < 0.05f) organ.ChordPulseIntensity01 = 0.0f;
                }
            }

            // Bellows stroke kinematics driven by thermal turbine flutter + manual dwarven pump drive
            float strokeRateHz = 0.65f + (1.45f * organ.ThermalDraftCoupling01) + (1.10f * organ.ManualPumpDrive01);
            organ.BellowsStrokePhaseRad = (organ.BellowsStrokePhaseRad + (MathF.Tau * strokeRateHz * FixedDeltaTime)) % MathF.Tau;
            float strokeWave = 0.5f + (0.5f * MathF.Sin(organ.BellowsStrokePhaseRad));
            organ.BellowsCompression01 = Math.Clamp(0.25f + (0.65f * strokeWave * MathF.Max(0.25f, organ.ThermalDraftCoupling01 + organ.ManualPumpDrive01 * 0.5f)), 0.0f, 1.0f);

            // Air intake volumetric inflow (m3/s) from stack-effect updraft + manual bellows pumping
            float airDensity = ComputeAirDensityKgM3(organ.MagmaDraftTempK);
            float thermalHeadPa = 0.5f * airDensity * updraftMps * updraftMps * 14.0f;
            float manualHeadPa = organ.ManualPumpDrive01 * 1150.0f;
            float chordSurgePa = organ.ChordPulseIntensity01 * 680.0f;
            float sealFactor = organ.IsWindchestSealed != 0 ? 1.0f : 0.62f;

            organ.TargetWindPressurePa = floodedIntake
                ? 0.0f
                : Math.Clamp((thermalHeadPa + manualHeadPa + chordSurgePa) * sealFactor, 0.0f, MaxWindchestPressurePa);

            float intakeFlowM3s = floodedIntake
                ? 0.0f
                : (0.045f * updraftMps) + (0.16f * organ.ManualPumpDrive01 * (0.6f + 0.8f * strokeWave));

            // Orifice discharge through opened basalt reed stop ranks
            float stopAreaM2 = ComputeStopOrificeAreaM2(organ.EnabledStops);
            float effectiveDeltaP = MathF.Max(0.0f, organ.WindchestPressurePa);
            float dischargeCoeff = organ.IsWindchestSealed != 0 ? 0.72f : 0.88f;
            float pipeFlowM3s = organ.EnabledStops == BasaltOrganStopRank.None
                ? 0.002f * MathF.Sqrt(effectiveDeltaP)
                : dischargeCoeff * stopAreaM2 * MathF.Sqrt((2.0f * effectiveDeltaP) / MathF.Max(0.25f, airDensity));

            // Continuity ODE for pleated bellows volume and windchest gauge pressure
            float netFlowM3s = intakeFlowM3s - pipeFlowM3s;
            organ.BellowsVolumeM3 = Math.Clamp(
                organ.BellowsVolumeM3 + (netFlowM3s * FixedDeltaTime),
                0.15f * organ.BellowsCapacityM3,
                organ.BellowsCapacityM3);

            float complianceDeltaP = (PolytropicGamma * AtmosphericPressurePa / MathF.Max(0.2f, organ.BellowsVolumeM3)) * (netFlowM3s * FixedDeltaTime);
            float targetRelaxP = (organ.TargetWindPressurePa - organ.WindchestPressurePa) * 0.14f;
            float reliefBleed = organ.WindchestPressurePa > ReliefValvePressurePa
                ? (organ.WindchestPressurePa - ReliefValvePressurePa) * 0.35f
                : 0.0f;

            organ.WindchestPressurePa = Math.Clamp(
                organ.WindchestPressurePa + (complianceDeltaP * 0.08f) + targetRelaxP - reliefBleed,
                0.0f,
                MaxWindchestPressurePa);

            if (floodedIntake)
            {
                organ.WindchestPressurePa *= 0.82f;
            }

            organ.MassAirflowKgPerSec = pipeFlowM3s * airDensity;

            // Acoustic reed excitation & radiated power
            bool canSound = !floodedIntake &&
                            organ.EnabledStops != BasaltOrganStopRank.None &&
                            organ.ChordMode != BasaltOrganChordMode.Dormant &&
                            organ.WindchestPressurePa >= MinSoundingPressurePa;

            float acousticPowerW = 0.0f;
            float splDb = 0.0f;
            float reedAmp01 = 0.0f;

            if (canSound)
            {
                float cadencePulse = organ.ChordMode switch
                {
                    BasaltOrganChordMode.ForgeDraftChorus => 0.78f + (0.22f * MathF.Sin(globalChorusPhaseRad * 3.0f + organ.OrganId)),
                    BasaltOrganChordMode.BeastWardingBass => 0.82f + (0.18f * MathF.Sin(globalChorusPhaseRad * 1.5f + organ.OrganId)),
                    BasaltOrganChordMode.CavernSignalFanfare => 0.75f + (0.25f * MathF.Abs(MathF.Sin(globalChorusPhaseRad * 4.0f + organ.OrganId))),
                    BasaltOrganChordMode.MagmaSurgeHymn => 0.88f + (0.12f * MathF.Sin(globalChorusPhaseRad * 2.0f + organ.OrganId)),
                    _ => 0.0f
                };

                float chordGain = 1.0f + (0.45f * organ.ChordPulseIntensity01);
                acousticPowerW = MathF.Max(
                    0.0f,
                    ReedAcousticEfficiency * organ.WindchestPressurePa * pipeFlowM3s * cadencePulse * chordGain);

                if (acousticPowerW > AcousticReferencePowerWatts)
                {
                    splDb = Math.Clamp(10.0f * MathF.Log10(acousticPowerW / AcousticReferencePowerWatts), 0.0f, 142.0f);
                }

                reedAmp01 = Math.Clamp((organ.WindchestPressurePa / ReliefValvePressurePa) * cadencePulse, 0.0f, 1.0f);
            }

            organ.AcousticPowerWatts = acousticPowerW;
            organ.SoundPressureLevelDb = splDb;
            organ.ReedVibrationAmplitude01 = reedAmp01;
            organ.HarmonicRichness01 = ComputeStopHarmonicRichness(organ.EnabledStops);

            // Couple acoustic pressure waves into VolumetricAcousticWaveEngine (when attached)
            if (acousticEngine != null && canSound && acousticPowerW > 0.01f && (microTickIndex % 4UL) == 0UL)
            {
                int gx = (int)MathF.Floor(organ.Position.X - _acousticGridAnchorWorld.X) + (acousticEngine.DimX / 2);
                int gy = (int)MathF.Floor(organ.Position.Y - _acousticGridAnchorWorld.Y) + (acousticEngine.DimY / 2);
                int gz = (int)MathF.Floor(organ.Position.Z - _acousticGridAnchorWorld.Z) + (acousticEngine.DimZ / 2);
                if (gx >= 0 && gx < acousticEngine.DimX &&
                    gy >= 0 && gy < acousticEngine.DimY &&
                    gz >= 0 && gz < acousticEngine.DimZ)
                {
                    float impulsePa = Math.Clamp(MathF.Sqrt(acousticPowerW) * 1.45f, 0.05f, 45.0f);
                    acousticEngine.InjectImpulse(gx, gy, gz, impulsePa);
                }
            }

            // Couple Forge-Draft Chorus & Beast-Warding Bass to UnifiedPotentialField and CausalFluxBus
            float wardStepNs = 0.0f;
            float forgeBoost01 = 0.0f;

            if (canSound)
            {
                bool hasSubBass = (organ.EnabledStops & BasaltOrganStopRank.SubBassBourdon16) != 0;
                if (hasSubBass || organ.ChordMode == BasaltOrganChordMode.BeastWardingBass || organ.ChordMode == BasaltOrganChordMode.MagmaSurgeHymn)
                {
                    float bassWeight = organ.ChordMode == BasaltOrganChordMode.BeastWardingBass ? 1.45f : 0.85f;
                    wardStepNs = MathF.Min(18.0f, (acousticPowerW * 0.12f * bassWeight)) * FixedDeltaTime * 8.0f;
                }

                if (organ.ChordMode == BasaltOrganChordMode.ForgeDraftChorus || organ.ChordMode == BasaltOrganChordMode.MagmaSurgeHymn)
                {
                    forgeBoost01 = Math.Clamp(reedAmp01 * (0.55f + 0.45f * organ.ThermalDraftCoupling01), 0.0f, 1.0f);
                }

                if (unifiedField != null)
                {
                    int ux = (int)MathF.Floor(organ.Position.X);
                    int uy = (int)MathF.Floor(organ.Position.Y);
                    int uz = (int)MathF.Floor(organ.Position.Z);

                    if (forgeBoost01 > 0.05f)
                    {
                        float draftHeatJ = forgeBoost01 * 280.0f * FixedDeltaTime;
                        unifiedField.AccumulateThermalFlux(ux, uy, uz, draftHeatJ);
                    }

                    if (wardStepNs > 0.02f)
                    {
                        unifiedField.AccumulateStressImpulse(ux, uy, uz, wardStepNs * 0.35f);
                    }
                }

                if (fluxBus != null && ((microTickIndex % 15UL) == 0UL || organ.ChordPulseTimerSec > 0.0f && (microTickIndex % 8UL) == 0UL))
                {
                    if (wardStepNs > 0.02f)
                    {
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            organ.Position + new Vector3(0.0f, 2.2f, 0.0f),
                            Math.Clamp(wardStepNs * 1.8f, 0.25f, 12.0f),
                            organ.CavernSignalRangeMeters,
                            microTickIndex,
                            CausalFluxKind.KineticShockwave,
                            FluxSourcePillarId));
                    }

                    if (forgeBoost01 > 0.08f)
                    {
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            organ.Position + new Vector3(0.0f, 1.1f, 0.0f),
                            Math.Clamp(forgeBoost01 * 3.8f, 0.2f, 8.0f),
                            organ.CavernSignalRangeMeters * 0.7f,
                            microTickIndex,
                            CausalFluxKind.Thermal,
                            FluxSourcePillarId));
                    }
                }
            }

            organ.BeastWardImpulseNs = wardStepNs;
            organ.TotalBeastWardImpulseNs += wardStepNs;
            organ.ForgeDraftBoost01 = forgeBoost01;

            // Operational state classification
            if (floodedIntake)
            {
                organ.OperationalState = BasaltOrganOperationalState.ChokedOrFlooded;
            }
            else if (organ.WindchestPressurePa >= ReliefValvePressurePa * 0.96f)
            {
                organ.OperationalState = BasaltOrganOperationalState.OverpressureVenting;
            }
            else if (canSound && (organ.ChordMode == BasaltOrganChordMode.BeastWardingBass || wardStepNs > 0.10f))
            {
                organ.OperationalState = BasaltOrganOperationalState.BeastWarding;
            }
            else if (canSound)
            {
                organ.OperationalState = BasaltOrganOperationalState.SoundingChorus;
            }
            else if (organ.WindchestPressurePa >= MinSoundingPressurePa)
            {
                organ.OperationalState = BasaltOrganOperationalState.WindchestPressurized;
            }
            else if (organ.ThermalDraftCoupling01 > 0.05f || organ.ManualPumpDrive01 > 0.05f)
            {
                organ.OperationalState = BasaltOrganOperationalState.DrawingDraft;
            }
            else
            {
                organ.OperationalState = BasaltOrganOperationalState.Silent;
            }
        }

        // Pass 2: Inter-organ Cavern Signal Chorus links
        _chorusLinkCount = 0;
        for (int i = 0; i < organs.Length; i++)
        {
            ref BasaltBellowsOrganNode a = ref organs[i];
            if (!a.IsSounding || a.SoundPressureLevelDb < 45.0f) continue;

            for (int j = i + 1; j < organs.Length; j++)
            {
                ref BasaltBellowsOrganNode b = ref organs[j];
                if (!b.IsSounding || b.SoundPressureLevelDb < 45.0f) continue;

                float maxSpan = MathF.Max(a.CavernSignalRangeMeters, b.CavernSignalRangeMeters) * 1.35f;
                float distSq = Vector3.DistanceSquared(a.Position, b.Position);
                if (distSq > maxSpan * maxSpan || distSq < 0.25f) continue;

                float dist = MathF.Sqrt(distSq);
                float proximity01 = Math.Clamp(1.0f - (dist / (maxSpan * 1.1f)), 0.10f, 1.0f);

                // Musical harmonic interval affinity (unison, octave, or perfect fifth)
                float ratio = MathF.Max(a.FundamentalFreqHz, b.FundamentalFreqHz) /
                              MathF.Max(1.0f, MathF.Min(a.FundamentalFreqHz, b.FundamentalFreqHz));
                float dUnison = MathF.Abs(ratio - 1.0f);
                float dFifth = MathF.Abs(ratio - 1.5f);
                float dOctave = MathF.Abs(ratio - 2.0f);
                float harmonicAffinity01 = Math.Clamp(1.0f - (MathF.Min(dUnison, MathF.Min(dFifth, dOctave)) * 1.25f), 0.35f, 1.0f);

                byte occluded = 0;
                float rockTransmission = 1.0f;
                Vector3 origin = a.Position + new Vector3(0.0f, 3.2f, 0.0f);
                Vector3 target = b.Position + new Vector3(0.0f, 3.2f, 0.0f);

                if (voxelWorld != null)
                {
                    Vector3 dir = Vector3.Normalize(target - origin);
                    if (VoxelRaycast.Cast(voxelWorld, origin, dir, dist, out VoxelRaycastHit hit, hitFluids: false))
                    {
                        if (!hit.Voxel.IsTransparent)
                        {
                            occluded = 1;
                            rockTransmission = 0.44f;
                        }
                    }
                    a.CoupledVoxelsCount++;
                    b.CoupledVoxelsCount++;
                }

                float clarity01 = Math.Clamp(proximity01 * harmonicAffinity01 * rockTransmission * 1.15f, 0.0f, 1.0f);
                if (clarity01 <= 0.12f) continue;

                a.CoupledChorusLinks++;
                b.CoupledChorusLinks++;

                if (_chorusLinkCount < MaxChorusLinks)
                {
                    ref BasaltSignalChorusLink link = ref _chorusLinks[_chorusLinkCount++];
                    link = new BasaltSignalChorusLink
                    {
                        SourceOrganId = a.OrganId,
                        TargetOrganId = b.OrganId,
                        Origin = origin,
                        TerminalPoint = target,
                        ResonanceClarity01 = clarity01,
                        ChorusAmplitudeDb = 0.5f * (a.SoundPressureLevelDb + b.SoundPressureLevelDb) * clarity01,
                        SpanMeters = dist,
                        PhaseOffsetRad = ((a.OrganId + b.OrganId) * 0.785398f) % MathF.Tau,
                        IsActive = 1,
                        IsRockOccluded = occluded,
                        Reserved = 0
                    };
                }
            }
        }

        // Pass 3: Aggregate snapshot telemetry and publish lock-free DoubleBufferedSnapshot
        int activeCount = 0;
        int soundingCount = 0;
        int wardingCount = 0;
        float sumPressure = 0.0f;
        float sumTempK = 0.0f;
        float peakDb = 0.0f;
        float totalPowerW = 0.0f;
        float totalWardNs = 0.0f;
        int totalVoxels = 0;

        for (int i = 0; i < organs.Length; i++)
        {
            ref readonly BasaltBellowsOrganNode organ = ref organs[i];
            if (organ.IsActive == 0) continue;

            activeCount++;
            if (organ.IsSounding) soundingCount++;
            if (organ.IsBeastWarding) wardingCount++;

            sumPressure += organ.WindchestPressurePa;
            sumTempK += organ.MagmaDraftTempK;
            if (organ.SoundPressureLevelDb > peakDb) peakDb = organ.SoundPressureLevelDb;
            totalPowerW += organ.AcousticPowerWatts;
            totalWardNs += organ.TotalBeastWardImpulseNs;
            totalVoxels += organ.CoupledVoxelsCount;
        }

        _latestFrame = new BasaltBellowsOrganSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveOrganCount = activeCount,
            SoundingOrganCount = soundingCount,
            BeastWardingCount = wardingCount,
            ActiveChorusLinkCount = _chorusLinkCount,
            MeanWindchestPressurePa = activeCount > 0 ? sumPressure / activeCount : 0.0f,
            MeanMagmaDraftTempK = activeCount > 0 ? sumTempK / activeCount : AmbientCavernTempK,
            PeakSoundLevelDb = peakDb,
            TotalAcousticPowerWatts = totalPowerW,
            TotalBeastWardImpulseNs = totalWardNs,
            GlobalChorusPhaseRad = globalChorusPhaseRad,
            CoupledVoxelsStepped = totalVoxels
        };

        BasaltBellowsOrganSnapshot targetSnapshot = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        targetSnapshot.CopyFrom(
            in _latestFrame,
            _organs.AsSpan(0, _organCount),
            _chorusLinks.AsSpan(0, _chorusLinkCount));
        _snapshotBuffer.Publish(targetSnapshot);
    }

    public void CaptureSnapshot(BasaltBellowsOrganSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _organs.AsSpan(0, _organCount),
            _chorusLinks.AsSpan(0, _chorusLinkCount));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetDeterministicSampleOffset(int slot, int radius, out int ox, out int oz)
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
