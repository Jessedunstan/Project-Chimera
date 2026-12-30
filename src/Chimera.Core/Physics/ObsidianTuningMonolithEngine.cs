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
/// Bronze mallet strike mode controlling modal excitation, harmonic partials,
/// and standing cavern-wave Q-factor damping on an <see cref="ObsidianMonolithNode"/>.
/// </summary>
public enum ObsidianMalletStrikeMode : byte
{
    Dormant = 0,
    FundamentalStrike = 1,
    HarmonicOvertone = 2,
    DampedMute = 3,
    ChorusSustain = 4
}

/// <summary>
/// Operational acoustic, structural, and harmonic regime of an <see cref="ObsidianMonolithNode"/>.
/// </summary>
public enum ObsidianMonolithOperationalState : byte
{
    Silent = 0,
    Resonating = 1,
    HarmonicShatter = 2,
    OreVeinRinging = 3,
    RuneChorusLocked = 4,
    FloodedDamped = 5,
    DetunedCracked = 6
}

/// <summary>
/// Sympathetic dwarven harmonic interval formed between two coupled obsidian spires.
/// </summary>
public enum RuneChorusIntervalKind : byte
{
    None = 0,
    Unison = 1,
    Octave = 2,
    PerfectFifth = 3,
    PerfectFourth = 4,
    DissonantBeat = 5
}

/// <summary>
/// Discrete harmonic interaction event emitted by <see cref="ObsidianTuningMonolithEngine"/>
/// for downstream consumption by <see cref="VoxelWorld"/>, <see cref="VolumetricAcousticWaveEngine"/>,
/// <see cref="CausalFluxBus"/>, and Godot presentation.
/// </summary>
public enum ObsidianHarmonicEventKind : byte
{
    None = 0,
    MalletStrike = 1,
    StalactiteShattered = 2,
    OreVeinRinging = 3,
    RuneChorusIgnited = 4,
    CavernOverpressure = 5
}

/// <summary>
/// Unmanaged state for a fluted volcanic-glass tuning monolith, articulated bronze mallet striker,
/// and standing cavern-wave resonator.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="ObsidianTuningMonolithEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ObsidianMonolithNode
{
    public uint MonolithId;
    public Vector3 Position;
    public float FacingYawRad;
    public float HeightMeters;
    public float TineWidthMeters;
    public float TineGapMeters;
    public float TemperingTrimHz;
    public float FundamentalFreqHz;
    public float OvertoneRatio;
    public float QualityFactorQ;
    public float EffectiveDampingPerSec;
    public float StandingWaveDisplacement01;
    public float StandingWaveVelocity;
    public float StandingWaveAmplitude01;
    public float StandingWavePhaseRad;
    public float CavernVolumeFactor01;
    public float AmbientTempK;
    public float SeismicExcitation01;
    public float AcousticPowerWatts;
    public float SoundPressureLevelDb;
    public float SignalRangeMeters;
    public float MalletSwingAngleRad;
    public float MalletStrikeTimerSec;
    public float ChorusTapIntervalSec;
    public float ChorusTapCountdownSec;
    public float StalactiteStressAccum01;
    public float OreRingingIntensity01;
    public float ChorusClarity01;
    public float ChorusPhaseErrorRad;
    public uint TotalStrikeCount;
    public uint ShatteredStalactiteCount;
    public int CoupledVoxelsCount;
    public int CoupledOreVeinsCount;
    public int CoupledChorusLinks;
    public ObsidianMalletStrikeMode StrikeMode;
    public ObsidianMonolithOperationalState OperationalState;
    public byte FluteCount;
    public byte IsActive;
    public byte IsAnchoredInStone;
    public byte IsFloodedDamped;
    public byte MalletStrikePulse;
    public byte ShatterPulse;
    public byte OreRingPulse;
    public byte IsMuted;

    /// <summary>Surrounding cavern temperature in Celsius.</summary>
    public readonly float AmbientTempC => SimulationConstants.KelvinToCelsius(AmbientTempK);

    /// <summary>Effective excitation frequency in Hz including active harmonic overtone partial.</summary>
    public readonly float ActiveExcitationFreqHz => FundamentalFreqHz * MathF.Max(1.0f, OvertoneRatio);

    /// <summary>True when the monolith sustains measurable standing-wave cavern energy.</summary>
    public readonly bool IsResonating =>
        IsActive != 0 &&
        StandingWaveAmplitude01 > 0.025f &&
        StrikeMode != ObsidianMalletStrikeMode.Dormant;
}

/// <summary>
/// Unmanaged subsurface ore-vein or gem cluster sympathetically ringing in response to an
/// <see cref="ObsidianMonolithNode"/> standing cavern wave.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ObsidianOreVeinResonanceNode
{
    public uint SourceMonolithId;
    public int VoxelX;
    public int VoxelY;
    public int VoxelZ;
    public Vector3 WorldPosition;
    public float RingingIntensity01;
    public float SympatheticFreqHz;
    public float AcousticImpedanceMatch01;
    public float DistanceMeters;
    public MaterialId OreMaterial;
    public byte IsActive;
    public byte IsGemOrCrystal;
}

/// <summary>
/// Unmanaged sympathetic rune-spire chorus bridge exchanging standing-wave phase and energy
/// between two fluted volcanic-glass monoliths.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RuneSpireChorusLink
{
    public uint SourceMonolithId;
    public uint TargetMonolithId;
    public Vector3 Origin;
    public Vector3 TerminalPoint;
    public float ChorusClarity01;
    public float PhaseErrorRad;
    public float SpanMeters;
    public float CoupledGainWatts;
    public float FreqRatio;
    public RuneChorusIntervalKind IntervalKind;
    public byte IsActive;
    public byte IsRockOccluded;
    public byte Pad0;

    /// <summary>True when solid cavern rock partially attenuates the standing-wave path.</summary>
    public readonly bool HasRockOcclusion => IsRockOccluded != 0;
}

/// <summary>
/// Fixed unmanaged harmonic event emitted by <see cref="ObsidianTuningMonolithEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ObsidianHarmonicEvent
{
    public ulong MicroTickIndex;
    public uint MonolithId;
    public Vector3 WorldPosition;
    public float Magnitude;
    public float FrequencyHz;
    public MaterialId TargetMaterial;
    public ObsidianHarmonicEventKind Kind;
    public byte Reserved;
}

/// <summary>
/// Unmanaged per-tick telemetry summary emitted by <see cref="ObsidianTuningMonolithEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ObsidianTuningMonolithSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveMonolithCount;
    public int ResonatingCount;
    public int ShatteringCount;
    public int OreRingingCount;
    public int ActiveChorusLinkCount;
    public int ActiveOreVeinCount;
    public int EventCount;
    public uint TotalStrikeCount;
    public uint TotalShatteredStalactites;
    public float MeanQualityFactorQ;
    public float MeanStandingAmplitude01;
    public float PeakSoundPressureLevelDb;
    public float TotalAcousticPowerWatts;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class ObsidianTuningMonolithSnapshot
{
    public bool Initialized;
    public ObsidianTuningMonolithSnapshotFrame Frame;
    public readonly ObsidianMonolithNode[] Monoliths =
        new ObsidianMonolithNode[ObsidianTuningMonolithEngine.MaxMonoliths];
    public readonly ObsidianOreVeinResonanceNode[] OreVeins =
        new ObsidianOreVeinResonanceNode[ObsidianTuningMonolithEngine.MaxOreVeinNodes];
    public readonly RuneSpireChorusLink[] ChorusLinks =
        new RuneSpireChorusLink[ObsidianTuningMonolithEngine.MaxChorusLinks];
    public readonly ObsidianHarmonicEvent[] Events =
        new ObsidianHarmonicEvent[ObsidianTuningMonolithEngine.MaxHarmonicEvents];
    public int MonolithCount;
    public int OreVeinCount;
    public int ChorusLinkCount;
    public int EventCount;

    public void CopyFrom(
        in ObsidianTuningMonolithSnapshotFrame frame,
        ReadOnlySpan<ObsidianMonolithNode> sourceMonoliths,
        ReadOnlySpan<ObsidianOreVeinResonanceNode> sourceOreVeins,
        ReadOnlySpan<RuneSpireChorusLink> sourceChorusLinks,
        ReadOnlySpan<ObsidianHarmonicEvent> sourceEvents)
    {
        Initialized = true;
        Frame = frame;

        int mCount = Math.Min(sourceMonoliths.Length, Monoliths.Length);
        sourceMonoliths.Slice(0, mCount).CopyTo(Monoliths);
        MonolithCount = mCount;

        int oCount = Math.Min(sourceOreVeins.Length, OreVeins.Length);
        sourceOreVeins.Slice(0, oCount).CopyTo(OreVeins);
        OreVeinCount = oCount;

        int cCount = Math.Min(sourceChorusLinks.Length, ChorusLinks.Length);
        sourceChorusLinks.Slice(0, cCount).CopyTo(ChorusLinks);
        ChorusLinkCount = cCount;

        int eCount = Math.Min(sourceEvents.Length, Events.Length);
        sourceEvents.Slice(0, eCount).CopyTo(Events);
        EventCount = eCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Obsidian Tuning Monolith, Cavern Standing-Wave Resonator,
/// Brittle Stalactite Shattering, Acoustic Ore-Vein Ringing, and Sympathetic Rune-Spire Chorus engine.
/// Coupled cleanly to <see cref="VoxelWorld"/>, <see cref="UnifiedPotentialField"/>,
/// <see cref="VolumetricAcousticWaveEngine"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class ObsidianTuningMonolithEngine
{
    public const int MaxMonoliths = 16;
    public const int MaxOreVeinNodes = 32;
    public const int MaxChorusLinks = 32;
    public const int MaxHarmonicEvents = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float ReferenceCavernTempK = 291.15f;
    public const float MinCavernTempK = 230.0f;
    public const float MaxCavernTempK = 560.0f;

    public const float DefaultHeightMeters = 3.40f;
    public const float MinHeightMeters = 1.60f;
    public const float MaxHeightMeters = 6.50f;
    public const float DefaultTineWidthMeters = 0.24f;
    public const float MinTineWidthMeters = 0.12f;
    public const float MaxTineWidthMeters = 0.48f;
    public const float DefaultTineGapMeters = 0.44f;
    public const float DefaultSignalRangeMeters = 36.0f;
    public const float MinSignalRangeMeters = 10.0f;
    public const float MaxSignalRangeMeters = 78.0f;
    public const float DefaultChorusTapIntervalSec = 4.50f;
    public const byte DefaultFluteCount = 6;

    // Euler-Bernoulli cantilever tuning-fork scaling factor calibrated to volcanic glass acoustic speed
    private const float CantileverBeamShapeFactor = 0.162f;
    private const float ObsidianThermalModulusSlopePerK = -0.00018f;
    private const float BaseObsidianQualityFactor = 68.0f;
    private const float AcousticReferencePowerWatts = 1.0e-12f;
    private const float StalactiteShatterSplThresholdDb = 98.0f;
    private const float StalactiteScanRadiusMeters = 8.0f;
    private const float OreScanRadiusMeters = 10.0f;
    private const byte FluxSourcePillarId = 18;

    private readonly ObsidianMonolithNode[] _monoliths = new ObsidianMonolithNode[MaxMonoliths];
    private readonly ObsidianOreVeinResonanceNode[] _oreVeins = new ObsidianOreVeinResonanceNode[MaxOreVeinNodes];
    private readonly RuneSpireChorusLink[] _chorusLinks = new RuneSpireChorusLink[MaxChorusLinks];
    private readonly ObsidianHarmonicEvent[] _events = new ObsidianHarmonicEvent[MaxHarmonicEvents];
    private readonly float[] _stalactiteFatigue = new float[MaxMonoliths];
    private readonly byte[] _previousChorusLockState = new byte[MaxMonoliths];

    private int _monolithCount;
    private int _oreVeinCount;
    private int _chorusLinkCount;
    private int _eventCount;
    private uint _nextMonolithId = 1u;
    private ObsidianTuningMonolithSnapshotFrame _latestFrame;

    private readonly ObsidianTuningMonolithSnapshot _backBufferA = new();
    private readonly ObsidianTuningMonolithSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<ObsidianTuningMonolithSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private VolumetricAcousticWaveEngine? _acousticEngine;
    private Vector3 _acousticGridAnchorWorld;

    public ObsidianTuningMonolithEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<ObsidianTuningMonolithSnapshot>(_backBufferA);
    }

    /// <summary>When true, fatigued hanging brittle stalactite voxels in <see cref="VoxelWorld"/> fracture into air.</summary>
    public bool EnableVoxelStalactiteShatter { get; set; } = true;

    public int MonolithCount => _monolithCount;
    public int OreVeinCount => _oreVeinCount;
    public int ChorusLinkCount => _chorusLinkCount;
    public int EventCount => _eventCount;
    public Vector3 AcousticGridAnchorWorld => _acousticGridAnchorWorld;
    public ref readonly ObsidianTuningMonolithSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<ObsidianMonolithNode> Monoliths => _monoliths.AsSpan(0, _monolithCount);
    public ReadOnlySpan<ObsidianOreVeinResonanceNode> OreVeins => _oreVeins.AsSpan(0, _oreVeinCount);
    public ReadOnlySpan<RuneSpireChorusLink> ChorusLinks => _chorusLinks.AsSpan(0, _chorusLinkCount);
    public ReadOnlySpan<ObsidianHarmonicEvent> RecentEvents => _events.AsSpan(0, _eventCount);
    public DoubleBufferedSnapshot<ObsidianTuningMonolithSnapshot> SnapshotBuffer => _snapshotBuffer;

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
        Array.Clear(_monoliths, 0, _monoliths.Length);
        Array.Clear(_oreVeins, 0, _oreVeins.Length);
        Array.Clear(_chorusLinks, 0, _chorusLinks.Length);
        Array.Clear(_events, 0, _events.Length);
        Array.Clear(_stalactiteFatigue, 0, _stalactiteFatigue.Length);
        Array.Clear(_previousChorusLockState, 0, _previousChorusLockState.Length);

        _monolithCount = 0;
        _oreVeinCount = 0;
        _chorusLinkCount = 0;
        _eventCount = 0;
        _nextMonolithId = 1u;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<ObsidianMonolithNode>.Empty,
            ReadOnlySpan<ObsidianOreVeinResonanceNode>.Empty,
            ReadOnlySpan<RuneSpireChorusLink>.Empty,
            ReadOnlySpan<ObsidianHarmonicEvent>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<ObsidianMonolithNode>.Empty,
            ReadOnlySpan<ObsidianOreVeinResonanceNode>.Empty,
            ReadOnlySpan<RuneSpireChorusLink>.Empty,
            ReadOnlySpan<ObsidianHarmonicEvent>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterMonolith(
        Vector3 position,
        float facingYawRad = 0.0f,
        float heightMeters = DefaultHeightMeters,
        float tineWidthMeters = DefaultTineWidthMeters,
        float tineGapMeters = DefaultTineGapMeters,
        byte fluteCount = DefaultFluteCount,
        float temperingTrimHz = 0.0f,
        ObsidianMalletStrikeMode strikeMode = ObsidianMalletStrikeMode.FundamentalStrike,
        float signalRangeMeters = DefaultSignalRangeMeters)
    {
        if (!IsFiniteVector(position) || _monolithCount >= MaxMonoliths)
        {
            return 0u;
        }

        float clampedHeight = Math.Clamp(float.IsFinite(heightMeters) ? heightMeters : DefaultHeightMeters, MinHeightMeters, MaxHeightMeters);
        float clampedWidth = Math.Clamp(float.IsFinite(tineWidthMeters) ? tineWidthMeters : DefaultTineWidthMeters, MinTineWidthMeters, MaxTineWidthMeters);
        float clampedGap = Math.Clamp(float.IsFinite(tineGapMeters) ? tineGapMeters : DefaultTineGapMeters, 0.18f, 1.20f);
        byte clampedFlutes = Math.Clamp(fluteCount, (byte)3, (byte)12);
        float clampedTrim = Math.Clamp(float.IsFinite(temperingTrimHz) ? temperingTrimHz : 0.0f, -180.0f, 320.0f);
        float clampedRange = Math.Clamp(float.IsFinite(signalRangeMeters) ? signalRangeMeters : DefaultSignalRangeMeters, MinSignalRangeMeters, MaxSignalRangeMeters);

        float fundamentalHz = ComputeObsidianFundamentalFreqHz(clampedHeight, clampedWidth, clampedFlutes, clampedTrim, ReferenceCavernTempK);
        float overtoneRatio = ResolveModeOvertoneRatio(strikeMode);

        uint id = _nextMonolithId++;
        int idx = _monolithCount++;
        _stalactiteFatigue[idx] = 0.0f;
        _previousChorusLockState[idx] = 0;

        _monoliths[idx] = new ObsidianMonolithNode
        {
            MonolithId = id,
            Position = position,
            FacingYawRad = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f,
            HeightMeters = clampedHeight,
            TineWidthMeters = clampedWidth,
            TineGapMeters = clampedGap,
            TemperingTrimHz = clampedTrim,
            FundamentalFreqHz = fundamentalHz,
            OvertoneRatio = overtoneRatio,
            QualityFactorQ = BaseObsidianQualityFactor,
            EffectiveDampingPerSec = (MathF.Tau * fundamentalHz) / (2.0f * BaseObsidianQualityFactor * 18.0f),
            StandingWaveDisplacement01 = 0.0f,
            StandingWaveVelocity = 0.0f,
            StandingWaveAmplitude01 = 0.0f,
            StandingWavePhaseRad = 0.0f,
            CavernVolumeFactor01 = 0.65f,
            AmbientTempK = ReferenceCavernTempK,
            SeismicExcitation01 = 0.0f,
            AcousticPowerWatts = 0.0f,
            SoundPressureLevelDb = 0.0f,
            SignalRangeMeters = clampedRange,
            MalletSwingAngleRad = 0.0f,
            MalletStrikeTimerSec = 0.0f,
            ChorusTapIntervalSec = DefaultChorusTapIntervalSec,
            ChorusTapCountdownSec = 0.45f * (idx + 1),
            StalactiteStressAccum01 = 0.0f,
            OreRingingIntensity01 = 0.0f,
            ChorusClarity01 = 0.0f,
            ChorusPhaseErrorRad = 0.0f,
            TotalStrikeCount = 0u,
            ShatteredStalactiteCount = 0u,
            CoupledVoxelsCount = 0,
            CoupledOreVeinsCount = 0,
            CoupledChorusLinks = 0,
            StrikeMode = strikeMode,
            OperationalState = ObsidianMonolithOperationalState.Silent,
            FluteCount = clampedFlutes,
            IsActive = 1,
            IsAnchoredInStone = 1,
            IsFloodedDamped = 0,
            MalletStrikePulse = 0,
            ShatterPulse = 0,
            OreRingPulse = 0,
            IsMuted = strikeMode == ObsidianMalletStrikeMode.DampedMute ? (byte)1 : (byte)0
        };

        return id;
    }

    public bool StrikeMonolith(
        uint monolithId,
        float strikeIntensity01 = 0.90f,
        ObsidianMalletStrikeMode? overrideMode = null)
    {
        int idx = FindMonolithIndex(monolithId);
        if (idx < 0) return false;

        ref ObsidianMonolithNode node = ref _monoliths[idx];
        if (overrideMode.HasValue)
        {
            node.StrikeMode = overrideMode.Value;
            node.IsMuted = overrideMode.Value == ObsidianMalletStrikeMode.DampedMute ? (byte)1 : (byte)0;
        }
        else if (node.StrikeMode == ObsidianMalletStrikeMode.Dormant)
        {
            node.StrikeMode = ObsidianMalletStrikeMode.FundamentalStrike;
        }

        float intensity = Math.Clamp(float.IsFinite(strikeIntensity01) ? strikeIntensity01 : 0.90f, 0.15f, 1.25f);
        if (node.IsFloodedDamped != 0)
        {
            intensity *= 0.35f;
        }

        node.OvertoneRatio = ResolveModeOvertoneRatio(node.StrikeMode);
        node.MalletStrikePulse = 1;
        node.MalletStrikeTimerSec = 0.42f;
        node.MalletSwingAngleRad = 0.62f;
        node.TotalStrikeCount++;

        float ampGain = node.IsMuted != 0 ? intensity * 0.28f : intensity;
        node.StandingWaveAmplitude01 = Math.Clamp(MathF.Max(node.StandingWaveAmplitude01, ampGain), 0.0f, 1.15f);
        node.StandingWaveDisplacement01 = Math.Clamp(node.StandingWaveDisplacement01 + (ampGain * 0.65f), -1.15f, 1.15f);
        float modalOmega = MathF.Min(28.0f, 8.5f * node.OvertoneRatio);
        node.StandingWaveVelocity = Math.Clamp(node.StandingWaveVelocity + (ampGain * modalOmega), -34.0f, 34.0f);

        return true;
    }

    public bool SetStrikeMode(uint monolithId, ObsidianMalletStrikeMode mode)
    {
        int idx = FindMonolithIndex(monolithId);
        if (idx < 0) return false;

        ref ObsidianMonolithNode node = ref _monoliths[idx];
        node.StrikeMode = mode;
        node.IsMuted = mode == ObsidianMalletStrikeMode.DampedMute ? (byte)1 : (byte)0;
        node.OvertoneRatio = ResolveModeOvertoneRatio(mode);
        if (mode == ObsidianMalletStrikeMode.Dormant)
        {
            node.StandingWaveAmplitude01 *= 0.15f;
        }
        return true;
    }

    public bool TuneMonolith(uint monolithId, float temperingTrimHz, float heightMeters = -1.0f)
    {
        int idx = FindMonolithIndex(monolithId);
        if (idx < 0) return false;

        ref ObsidianMonolithNode node = ref _monoliths[idx];
        if (float.IsFinite(temperingTrimHz))
        {
            node.TemperingTrimHz = Math.Clamp(temperingTrimHz, -180.0f, 320.0f);
        }
        if (float.IsFinite(heightMeters) && heightMeters > 0.0f)
        {
            node.HeightMeters = Math.Clamp(heightMeters, MinHeightMeters, MaxHeightMeters);
        }

        node.FundamentalFreqHz = ComputeObsidianFundamentalFreqHz(
            node.HeightMeters,
            node.TineWidthMeters,
            node.FluteCount,
            node.TemperingTrimHz,
            node.AmbientTempK);
        return true;
    }

    public bool SetDampingMute(uint monolithId, bool muted)
    {
        int idx = FindMonolithIndex(monolithId);
        if (idx < 0) return false;

        ref ObsidianMonolithNode node = ref _monoliths[idx];
        node.IsMuted = muted ? (byte)1 : (byte)0;
        if (muted)
        {
            node.StrikeMode = ObsidianMalletStrikeMode.DampedMute;
        }
        else if (node.StrikeMode == ObsidianMalletStrikeMode.DampedMute)
        {
            node.StrikeMode = ObsidianMalletStrikeMode.FundamentalStrike;
        }
        node.OvertoneRatio = ResolveModeOvertoneRatio(node.StrikeMode);
        return true;
    }

    /// <summary>
    /// Advances all obsidian tuning monoliths by exactly one fixed 60 Hz discrete micro-tick (0-byte GC).
    /// </summary>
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

        _eventCount = 0;
        _oreVeinCount = 0;
        _chorusLinkCount = 0;

        Span<ObsidianMonolithNode> monoliths = _monoliths.AsSpan(0, _monolithCount);

        // Pass 1: Cavern boundary sampling, Q-factor standing-wave modal oscillator, bronze mallet strikes,
        // brittle stalactite harmonic shattering, and subsurface ore-vein ringing.
        for (int i = 0; i < monoliths.Length; i++)
        {
            ref ObsidianMonolithNode m = ref monoliths[i];
            if (m.IsActive == 0) continue;

            m.CoupledVoxelsCount = 0;
            m.CoupledOreVeinsCount = 0;
            m.CoupledChorusLinks = 0;
            m.ShatterPulse = 0;
            m.OreRingPulse = 0;
            m.ChorusClarity01 = 0.0f;
            m.ChorusPhaseErrorRad = 0.0f;

            bool hadExternalStrike = m.MalletStrikePulse != 0;
            m.MalletStrikePulse = 0;

            float sampledTempSumK = 0.0f;
            float sampledTempCount = 0.0f;
            float seismicAccum = 0.0f;
            bool anchoredInStone = voxelWorld == null;
            bool chamberFlooded = false;
            int airSamples = 0;
            int totalCavernSamples = 0;

            int bx = (int)MathF.Floor(m.Position.X);
            int by = (int)MathF.Floor(m.Position.Y);
            int bz = (int)MathF.Floor(m.Position.Z);

            if (voxelWorld != null)
            {
                Voxel plinthVoxel = voxelWorld.GetVoxel(bx, by - 1, bz);
                m.CoupledVoxelsCount++;
                if (plinthVoxel.IsSolid)
                {
                    MaterialCategory cat = MaterialRegistry.GetProperties(plinthVoxel.Material).Category;
                    anchoredInStone =
                        cat == MaterialCategory.IgneousExtrusiveRock ||
                        cat == MaterialCategory.IgneousIntrusiveRock ||
                        cat == MaterialCategory.MetamorphicRock ||
                        cat == MaterialCategory.SedimentaryRock ||
                        cat == MaterialCategory.Metal;
                }
                if (plinthVoxel.IsFluid && plinthVoxel.FluidDepth1To7 >= 4)
                {
                    chamberFlooded = true;
                }

                uint slotSeed = (uint)(microTickIndex + (ulong)(m.MonolithId * 11U));
                for (int s = 0; s < 8; s++)
                {
                    GetDeterministicSampleOffset((int)((slotSeed + (uint)s) & 7U), 2 + (s & 1), out int ox, out int oz);
                    int sy = by + 1 + (s % 3);
                    Voxel v = voxelWorld.GetVoxel(bx + ox, sy, bz + oz);
                    m.CoupledVoxelsCount++;
                    totalCavernSamples++;

                    if (!v.IsSolid) airSamples++;

                    if (v.TemperatureK > 0)
                    {
                        sampledTempSumK += Math.Clamp((float)v.TemperatureK, MinCavernTempK, MaxCavernTempK);
                        sampledTempCount += 1.0f;
                    }

                    if (v.IsFluid && v.FluidDepth1To7 >= 4)
                    {
                        RawMaterialProperties fluidProps = MaterialRegistry.GetProperties(v.Material);
                        if (fluidProps.Category == MaterialCategory.Liquid && v.TemperatureK < 450)
                        {
                            chamberFlooded = true;
                        }
                    }
                }
            }

            if (unifiedField != null)
            {
                for (int s = 0; s < 4; s++)
                {
                    GetDeterministicSampleOffset(s * 2, 1, out int ox, out int oz);
                    if (unifiedField.TryGetCell(bx + ox, by - 1, bz + oz, out UnifiedCellState cell))
                    {
                        m.CoupledVoxelsCount++;
                        if (float.IsFinite(cell.TemperatureKelvin))
                        {
                            sampledTempSumK += Math.Clamp(cell.TemperatureKelvin, MinCavernTempK, MaxCavernTempK);
                            sampledTempCount += 1.0f;
                        }

                        float waveAmp = float.IsFinite(cell.SeismicWaveAmplitude) ? MathF.Abs(cell.SeismicWaveAmplitude) : 0.0f;
                        float waveVel = float.IsFinite(cell.SeismicWaveVelocity) ? MathF.Abs(cell.SeismicWaveVelocity) : 0.0f;
                        float fracture = float.IsFinite(cell.FractureDamage01) ? Math.Clamp(cell.FractureDamage01, 0.0f, 1.0f) : 0.0f;
                        seismicAccum += (waveAmp * 1.45f) + (waveVel * 0.42f) + (fracture * 0.30f);

                        if (float.IsFinite(cell.WaterMassKg) && cell.WaterMassKg > 500.0f)
                        {
                            chamberFlooded = true;
                        }
                    }
                }
            }

            if (fluxBus != null)
            {
                float seismicFlux = fluxBus.Sample(m.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                float caveInFlux = fluxBus.Sample(m.Position, CausalFluxKind.StructuralCaveIn, microTickIndex);
                float shockFlux = fluxBus.Sample(m.Position, CausalFluxKind.KineticShockwave, microTickIndex);
                float thermalFlux = fluxBus.Sample(m.Position, CausalFluxKind.Thermal, microTickIndex);

                if (float.IsFinite(seismicFlux) && seismicFlux > 0.0f) seismicAccum += seismicFlux * 0.32f;
                if (float.IsFinite(caveInFlux) && caveInFlux > 0.0f) seismicAccum += caveInFlux * 0.48f;
                if (float.IsFinite(shockFlux) && shockFlux > 0.0f) seismicAccum += shockFlux * 0.22f;
                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    sampledTempSumK += Math.Clamp(ReferenceCavernTempK + (thermalFlux * 24.0f), MinCavernTempK, MaxCavernTempK);
                    sampledTempCount += 1.0f;
                }
            }

            float targetTempK = sampledTempCount > 0.0f
                ? Math.Clamp(sampledTempSumK / sampledTempCount, MinCavernTempK, MaxCavernTempK)
                : ReferenceCavernTempK;
            m.AmbientTempK += (targetTempK - m.AmbientTempK) * 0.06f;

            float targetCavernVol = totalCavernSamples > 0
                ? Math.Clamp(airSamples / (float)totalCavernSamples, 0.15f, 1.0f)
                : 0.72f;
            m.CavernVolumeFactor01 += (targetCavernVol - m.CavernVolumeFactor01) * 0.08f;

            float targetSeismic01 = Math.Clamp(seismicAccum * 0.36f, 0.0f, 1.0f);
            m.SeismicExcitation01 += (targetSeismic01 - m.SeismicExcitation01) * 0.22f;

            m.IsAnchoredInStone = anchoredInStone ? (byte)1 : (byte)0;
            m.IsFloodedDamped = chamberFlooded ? (byte)1 : (byte)0;

            // Update thermal volcanic-glass fundamental frequency
            m.FundamentalFreqHz = ComputeObsidianFundamentalFreqHz(
                m.HeightMeters,
                m.TineWidthMeters,
                m.FluteCount,
                m.TemperingTrimHz,
                m.AmbientTempK);
            m.OvertoneRatio = ResolveModeOvertoneRatio(m.StrikeMode);

            // Automated chorus-sustain bronze mallet strikes when in ChorusSustain mode
            if (m.StrikeMode == ObsidianMalletStrikeMode.ChorusSustain && m.IsFloodedDamped == 0)
            {
                m.ChorusTapCountdownSec -= FixedDeltaTime;
                if (m.ChorusTapCountdownSec <= 0.0f)
                {
                    m.ChorusTapCountdownSec += Math.Max(1.5f, m.ChorusTapIntervalSec);
                    StrikeMonolith(m.MonolithId, 0.78f, ObsidianMalletStrikeMode.ChorusSustain);
                    hadExternalStrike = true;
                }
            }

            if (hadExternalStrike)
            {
                EmitEvent(
                    microTickIndex,
                    m.MonolithId,
                    m.Position + new Vector3(0.0f, m.HeightMeters * 0.72f, 0.0f),
                    m.StandingWaveAmplitude01,
                    m.ActiveExcitationFreqHz,
                    MaterialId.RockObsidian,
                    ObsidianHarmonicEventKind.MalletStrike);
            }

            // Compute Standing Cavern-Wave Quality Factor Q & envelope damping
            float anchorFactor = m.IsAnchoredInStone != 0 ? 1.0f : 0.62f;
            float fluteResonanceBonus = 1.0f + ((m.FluteCount - 3) * 0.045f);
            float cavernQ = BaseObsidianQualityFactor * anchorFactor * fluteResonanceBonus * (0.45f + (0.65f * m.CavernVolumeFactor01));
            if (m.IsFloodedDamped != 0) cavernQ *= 0.08f;
            else if (m.IsMuted != 0 || m.StrikeMode == ObsidianMalletStrikeMode.DampedMute) cavernQ *= 0.14f;
            else if (m.StrikeMode == ObsidianMalletStrikeMode.HarmonicOvertone) cavernQ *= 0.82f;

            m.QualityFactorQ = Math.Clamp(cavernQ, 2.5f, 120.0f);

            // Damping rate (zeta * omega_eff) scaled so high-Q volcanic glass rings smoothly over ~15-28s and settles cleanly
            float modalVisualOmega = MathF.Min(26.0f, 8.0f * m.OvertoneRatio);
            float effectiveDecayPerSec = Math.Clamp(20.0f / m.QualityFactorQ, 0.22f, 4.50f);
            m.EffectiveDampingPerSec = effectiveDecayPerSec;

            // Seismic excitation can gently wake nearby monoliths
            if (m.SeismicExcitation01 > 0.18f && m.IsMuted == 0 && m.StrikeMode != ObsidianMalletStrikeMode.Dormant)
            {
                float seismicDrive = m.SeismicExcitation01 * 0.35f * FixedDeltaTime;
                m.StandingWaveAmplitude01 = Math.Clamp(m.StandingWaveAmplitude01 + seismicDrive, 0.0f, 1.0f);
                m.StandingWaveVelocity += m.SeismicExcitation01 * 2.2f * MathF.Sin((microTickIndex * 0.31f) + m.MonolithId);
            }

            // Standing-wave damped harmonic oscillator step
            float springAccel = -(modalVisualOmega * modalVisualOmega) * m.StandingWaveDisplacement01
                                - (2.0f * effectiveDecayPerSec * m.StandingWaveVelocity);
            m.StandingWaveVelocity = Math.Clamp(m.StandingWaveVelocity + (springAccel * FixedDeltaTime), -40.0f, 40.0f);
            m.StandingWaveDisplacement01 = Math.Clamp(m.StandingWaveDisplacement01 + (m.StandingWaveVelocity * FixedDeltaTime), -1.2f, 1.2f);

            float envelopeDecay = MathF.Exp(-effectiveDecayPerSec * FixedDeltaTime);
            m.StandingWaveAmplitude01 *= envelopeDecay;
            if (m.StandingWaveAmplitude01 < 0.0015f)
            {
                m.StandingWaveAmplitude01 = 0.0f;
                m.StandingWaveDisplacement01 *= 0.85f;
                m.StandingWaveVelocity *= 0.85f;
            }

            // Continuous acoustic phase accumulation at visual-safe phase rate + true Hz reference
            float phaseStep = (modalVisualOmega * FixedDeltaTime) % MathF.Tau;
            m.StandingWavePhaseRad = (m.StandingWavePhaseRad + phaseStep) % MathF.Tau;

            // Bronze mallet swing decay
            if (m.MalletStrikeTimerSec > 0.0f)
            {
                m.MalletStrikeTimerSec = MathF.Max(0.0f, m.MalletStrikeTimerSec - FixedDeltaTime);
                float tNorm = m.MalletStrikeTimerSec / 0.42f;
                m.MalletSwingAngleRad = 0.62f * tNorm * MathF.Cos((1.0f - tNorm) * MathF.PI * 1.5f);
            }
            else
            {
                m.MalletSwingAngleRad *= 0.86f;
                if (MathF.Abs(m.MalletSwingAngleRad) < 0.002f) m.MalletSwingAngleRad = 0.0f;
            }

            // Acoustic power & SPL (dB)
            if (m.StandingWaveAmplitude01 > 0.002f && m.IsFloodedDamped == 0)
            {
                float ampSq = m.StandingWaveAmplitude01 * m.StandingWaveAmplitude01;
                float qGain = 0.55f + MathF.Min(1.25f, m.QualityFactorQ / 64.0f);
                m.AcousticPowerWatts = 9.5f * ampSq * qGain;
                m.SoundPressureLevelDb = m.AcousticPowerWatts > AcousticReferencePowerWatts
                    ? Math.Clamp(10.0f * MathF.Log10(m.AcousticPowerWatts / AcousticReferencePowerWatts), 0.0f, 136.0f)
                    : 0.0f;
            }
            else
            {
                m.AcousticPowerWatts = 0.0f;
                m.SoundPressureLevelDb = 0.0f;
            }

            // M2-A: Brittle stalactite harmonic shattering
            EvaluateStalactiteHarmonicShatter(ref m, i, microTickIndex, voxelWorld, unifiedField, fluxBus);

            // M2-B: Acoustic ore-vein ringing
            EvaluateAcousticOreVeinRinging(ref m, microTickIndex, voxelWorld, fluxBus);

            // Couple strong standing waves to VolumetricAcousticWaveEngine, UnifiedPotentialField & CausalFluxBus
            if (m.AcousticPowerWatts > 0.04f && acousticEngine != null && (microTickIndex % 4UL) == 0UL)
            {
                int gx = (int)MathF.Floor(m.Position.X - _acousticGridAnchorWorld.X) + (acousticEngine.DimX / 2);
                int gy = (int)MathF.Floor(m.Position.Y + (m.HeightMeters * 0.65f) - _acousticGridAnchorWorld.Y) + (acousticEngine.DimY / 2);
                int gz = (int)MathF.Floor(m.Position.Z - _acousticGridAnchorWorld.Z) + (acousticEngine.DimZ / 2);
                if (gx >= 0 && gx < acousticEngine.DimX &&
                    gy >= 0 && gy < acousticEngine.DimY &&
                    gz >= 0 && gz < acousticEngine.DimZ)
                {
                    float impulsePa = Math.Clamp(MathF.Sqrt(m.AcousticPowerWatts) * 1.95f, 0.08f, 45.0f);
                    acousticEngine.InjectImpulse(gx, gy, gz, impulsePa);
                }
            }

            if (hadExternalStrike)
            {
                if (unifiedField != null)
                {
                    unifiedField.AccumulateStressImpulse(bx, by, bz, 3.2f * m.StandingWaveAmplitude01);
                }

                if (fluxBus != null)
                {
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        m.Position + new Vector3(0.0f, m.HeightMeters * 0.65f, 0.0f),
                        Math.Clamp(4.2f * m.StandingWaveAmplitude01, 0.5f, 11.0f),
                        m.SignalRangeMeters,
                        microTickIndex,
                        CausalFluxKind.KineticShockwave,
                        FluxSourcePillarId));
                }
            }
        }

        // Pass 2 (M2-C): Sympathetic Rune-Spire Chorus coupling between nearby resonating monoliths
        EvaluateSympatheticRuneSpireChorus(microTickIndex, monoliths, voxelWorld, fluxBus);

        // Pass 3: Classify operational states and publish lock-free DoubleBufferedSnapshot
        int activeCount = 0;
        int resonatingCount = 0;
        int shatteringCount = 0;
        int oreRingingCount = 0;
        uint totalStrikes = 0u;
        uint totalShattered = 0u;
        float sumQ = 0.0f;
        float sumAmp = 0.0f;
        float peakSplDb = 0.0f;
        float totalPowerW = 0.0f;
        int totalVoxels = 0;

        for (int i = 0; i < monoliths.Length; i++)
        {
            ref ObsidianMonolithNode m = ref monoliths[i];
            if (m.IsActive == 0) continue;

            if (m.IsFloodedDamped != 0)
            {
                m.OperationalState = ObsidianMonolithOperationalState.FloodedDamped;
            }
            else if (m.ShatterPulse != 0 || m.StalactiteStressAccum01 >= 0.65f)
            {
                m.OperationalState = ObsidianMonolithOperationalState.HarmonicShatter;
            }
            else if (m.CoupledChorusLinks > 0 && m.ChorusClarity01 >= 0.35f)
            {
                m.OperationalState = ObsidianMonolithOperationalState.RuneChorusLocked;
            }
            else if (m.OreRingingIntensity01 >= 0.25f)
            {
                m.OperationalState = ObsidianMonolithOperationalState.OreVeinRinging;
            }
            else if (m.IsAnchoredInStone == 0)
            {
                m.OperationalState = ObsidianMonolithOperationalState.DetunedCracked;
            }
            else if (m.IsResonating)
            {
                m.OperationalState = ObsidianMonolithOperationalState.Resonating;
            }
            else
            {
                m.OperationalState = ObsidianMonolithOperationalState.Silent;
            }

            byte nowLocked = m.OperationalState == ObsidianMonolithOperationalState.RuneChorusLocked ? (byte)1 : (byte)0;
            if (nowLocked != 0 && _previousChorusLockState[i] == 0)
            {
                EmitEvent(
                    microTickIndex,
                    m.MonolithId,
                    m.Position + new Vector3(0.0f, m.HeightMeters, 0.0f),
                    m.ChorusClarity01,
                    m.ActiveExcitationFreqHz,
                    MaterialId.RockObsidian,
                    ObsidianHarmonicEventKind.RuneChorusIgnited);
            }
            _previousChorusLockState[i] = nowLocked;

            activeCount++;
            if (m.IsResonating) resonatingCount++;
            if (m.OperationalState == ObsidianMonolithOperationalState.HarmonicShatter) shatteringCount++;
            if (m.OreRingingIntensity01 >= 0.25f) oreRingingCount++;

            totalStrikes += m.TotalStrikeCount;
            totalShattered += m.ShatteredStalactiteCount;
            sumQ += m.QualityFactorQ;
            sumAmp += m.StandingWaveAmplitude01;
            if (m.SoundPressureLevelDb > peakSplDb) peakSplDb = m.SoundPressureLevelDb;
            totalPowerW += m.AcousticPowerWatts;
            totalVoxels += m.CoupledVoxelsCount;
        }

        _latestFrame = new ObsidianTuningMonolithSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveMonolithCount = activeCount,
            ResonatingCount = resonatingCount,
            ShatteringCount = shatteringCount,
            OreRingingCount = oreRingingCount,
            ActiveChorusLinkCount = _chorusLinkCount,
            ActiveOreVeinCount = _oreVeinCount,
            EventCount = _eventCount,
            TotalStrikeCount = totalStrikes,
            TotalShatteredStalactites = totalShattered,
            MeanQualityFactorQ = activeCount > 0 ? sumQ / activeCount : 0.0f,
            MeanStandingAmplitude01 = activeCount > 0 ? sumAmp / activeCount : 0.0f,
            PeakSoundPressureLevelDb = peakSplDb,
            TotalAcousticPowerWatts = totalPowerW,
            CoupledVoxelsStepped = totalVoxels
        };

        ObsidianTuningMonolithSnapshot targetSnapshot = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        targetSnapshot.CopyFrom(
            in _latestFrame,
            _monoliths.AsSpan(0, _monolithCount),
            _oreVeins.AsSpan(0, _oreVeinCount),
            _chorusLinks.AsSpan(0, _chorusLinkCount),
            _events.AsSpan(0, _eventCount));
        _snapshotBuffer.Publish(targetSnapshot);
    }

    public void CaptureSnapshot(ObsidianTuningMonolithSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _monoliths.AsSpan(0, _monolithCount),
            _oreVeins.AsSpan(0, _oreVeinCount),
            _chorusLinks.AsSpan(0, _chorusLinkCount),
            _events.AsSpan(0, _eventCount));
    }

    private void EvaluateStalactiteHarmonicShatter(
        ref ObsidianMonolithNode m,
        int monolithIdx,
        ulong microTickIndex,
        VoxelWorld? voxelWorld,
        UnifiedPotentialField? unifiedField,
        CausalFluxBus? fluxBus)
    {
        if (!m.IsResonating || m.SoundPressureLevelDb < StalactiteShatterSplThresholdDb)
        {
            _stalactiteFatigue[monolithIdx] = MathF.Max(0.0f, _stalactiteFatigue[monolithIdx] - (0.35f * FixedDeltaTime));
            m.StalactiteStressAccum01 = _stalactiteFatigue[monolithIdx];
            return;
        }

        float modeShatterGain = m.StrikeMode == ObsidianMalletStrikeMode.HarmonicOvertone ? 1.85f : 0.80f;
        float excessSpl01 = Math.Clamp((m.SoundPressureLevelDb - StalactiteShatterSplThresholdDb) / 28.0f, 0.0f, 1.0f);

        if (voxelWorld == null)
        {
            _stalactiteFatigue[monolithIdx] = MathF.Max(0.0f, _stalactiteFatigue[monolithIdx] - (0.20f * FixedDeltaTime));
            m.StalactiteStressAccum01 = _stalactiteFatigue[monolithIdx];
            return;
        }

        int bx = (int)MathF.Floor(m.Position.X);
        int by = (int)MathF.Floor(m.Position.Y);
        int bz = (int)MathF.Floor(m.Position.Z);

        // Deterministic ceiling probe sweep for hanging brittle stalactite tips
        uint sweepPhase = (uint)(microTickIndex + (ulong)(m.MonolithId * 17U));
        int radius = 2 + (int)((sweepPhase >> 3) % (uint)(StalactiteScanRadiusMeters - 1.0f));
        GetDeterministicSampleOffset((int)(sweepPhase & 7U), radius, out int ox, out int oz);

        int foundX = 0;
        int foundY = 0;
        int foundZ = 0;
        MaterialId foundMat = MaterialId.None;
        float foundFractureThreshold = 0.0f;

        for (int dy = 3; dy <= 10; dy++)
        {
            int sx = bx + ox;
            int sy = by + dy;
            int sz = bz + oz;
            Voxel v = voxelWorld.GetVoxel(sx, sy, sz);
            m.CoupledVoxelsCount++;
            if (!v.IsSolid || v.Material == MaterialId.RockSlade) continue;

            Voxel below = voxelWorld.GetVoxel(sx, sy - 1, sz);
            Voxel above = voxelWorld.GetVoxel(sx, sy + 1, sz);
            if (!below.IsAir || !above.IsSolid) continue;

            RawMaterialProperties props = MaterialRegistry.GetProperties(v.Material);
            bool isBrittleMineral =
                props.Category == MaterialCategory.SedimentaryRock ||
                props.Category == MaterialCategory.MetamorphicRock ||
                props.Category == MaterialCategory.IgneousExtrusiveRock ||
                props.Category == MaterialCategory.Gem;
            if (!isBrittleMineral) continue;

            // Cantilever harmonic coupling: higher acoustic speed / moderate tensile fracture matches high overtones
            float naturalBandMatch = Math.Clamp(1.0f - (MathF.Abs(m.ActiveExcitationFreqHz - 440.0f) / 680.0f), 0.35f, 1.0f);
            foundX = sx;
            foundY = sy;
            foundZ = sz;
            foundMat = v.Material;
            foundFractureThreshold = Math.Max(0.25f, (props.TensileFracture / 28000.0f) / naturalBandMatch);
            break;
        }

        if (foundMat != MaterialId.None)
        {
            float fatigueStep = excessSpl01 * modeShatterGain * (1.25f / Math.Max(0.35f, foundFractureThreshold)) * FixedDeltaTime;
            _stalactiteFatigue[monolithIdx] = Math.Clamp(_stalactiteFatigue[monolithIdx] + fatigueStep, 0.0f, 1.25f);
            m.StalactiteStressAccum01 = Math.Clamp(_stalactiteFatigue[monolithIdx], 0.0f, 1.0f);

            if (_stalactiteFatigue[monolithIdx] >= 1.0f)
            {
                _stalactiteFatigue[monolithIdx] = 0.0f;
                m.StalactiteStressAccum01 = 0.0f;
                m.ShatterPulse = 1;
                m.ShatteredStalactiteCount++;

                if (EnableVoxelStalactiteShatter)
                {
                    voxelWorld.SetVoxel(foundX, foundY, foundZ, Voxel.Air);
                }

                var shatterPos = new Vector3(foundX + 0.5f, foundY + 0.5f, foundZ + 0.5f);
                unifiedField?.AccumulateStressImpulse(foundX, foundY, foundZ, 6.5f * m.StandingWaveAmplitude01);
                fluxBus?.Emit(CausalFluxQuantum.Create(
                    shatterPos,
                    Math.Clamp(5.5f * m.StandingWaveAmplitude01, 1.0f, 12.0f),
                    9.0f,
                    microTickIndex,
                    CausalFluxKind.StructuralCaveIn,
                    FluxSourcePillarId));

                EmitEvent(
                    microTickIndex,
                    m.MonolithId,
                    shatterPos,
                    m.StandingWaveAmplitude01,
                    m.ActiveExcitationFreqHz,
                    foundMat,
                    ObsidianHarmonicEventKind.StalactiteShattered);
            }
        }
        else
        {
            _stalactiteFatigue[monolithIdx] = MathF.Max(0.0f, _stalactiteFatigue[monolithIdx] - (0.18f * FixedDeltaTime));
            m.StalactiteStressAccum01 = _stalactiteFatigue[monolithIdx];
        }
    }

    private void EvaluateAcousticOreVeinRinging(
        ref ObsidianMonolithNode m,
        ulong microTickIndex,
        VoxelWorld? voxelWorld,
        CausalFluxBus? fluxBus)
    {
        if (!m.IsResonating || voxelWorld == null)
        {
            m.OreRingingIntensity01 *= 0.90f;
            if (m.OreRingingIntensity01 < 0.005f) m.OreRingingIntensity01 = 0.0f;
            return;
        }

        int bx = (int)MathF.Floor(m.Position.X);
        int by = (int)MathF.Floor(m.Position.Y);
        int bz = (int)MathF.Floor(m.Position.Z);

        float maxRing01 = 0.0f;
        int veinsHit = 0;

        // Deterministic radial subsurface probe sweep across cavern walls & floor veins (360 lattice points / 10 ticks)
        int tickPhase = (int)(microTickIndex % 10UL);
        int baseIdx = tickPhase * 36;
        for (int probe = 0; probe < 36; probe++)
        {
            int globalIdx = baseIdx + probe;
            int radius = 2 + (globalIdx % 9);
            int slot = ((globalIdx / 9) + (int)(m.MonolithId * 3u)) & 7;
            GetDeterministicSampleOffset(slot, radius, out int ox, out int oz);
            int oy = ((globalIdx / 72) % 5) - 2;
            int vx = bx + ox;
            int vy = by + oy;
            int vz = bz + oz;

            Voxel v = voxelWorld.GetVoxel(vx, vy, vz);
            m.CoupledVoxelsCount++;
            if (!v.IsSolid) continue;

            RawMaterialProperties props = MaterialRegistry.GetProperties(v.Material);
            bool isResonantVein =
                props.Category == MaterialCategory.Ore ||
                props.Category == MaterialCategory.Gem ||
                props.Category == MaterialCategory.Metal;
            if (!isResonantVein) continue;

            float dist = MathF.Sqrt((ox * ox) + (oy * oy) + (oz * oz));
            float distAtten = Math.Clamp(1.0f - (dist / (OreScanRadiusMeters * 1.25f)), 0.15f, 1.0f);
            float impedanceMatch = Math.Clamp(props.AcousticSpeedMs / 6200.0f, 0.30f, 1.0f);
            float ring01 = Math.Clamp(m.StandingWaveAmplitude01 * distAtten * impedanceMatch * 1.15f, 0.0f, 1.0f);
            if (ring01 < 0.08f) continue;

            veinsHit++;
            if (ring01 > maxRing01) maxRing01 = ring01;

            if (_oreVeinCount < MaxOreVeinNodes)
            {
                float oreFreq = m.ActiveExcitationFreqHz * (0.85f + (0.30f * impedanceMatch));
                var worldPos = new Vector3(vx + 0.5f, vy + 0.5f, vz + 0.5f);
                _oreVeins[_oreVeinCount++] = new ObsidianOreVeinResonanceNode
                {
                    SourceMonolithId = m.MonolithId,
                    VoxelX = vx,
                    VoxelY = vy,
                    VoxelZ = vz,
                    WorldPosition = worldPos,
                    RingingIntensity01 = ring01,
                    SympatheticFreqHz = oreFreq,
                    AcousticImpedanceMatch01 = impedanceMatch,
                    DistanceMeters = dist,
                    OreMaterial = v.Material,
                    IsActive = 1,
                    IsGemOrCrystal = props.Category == MaterialCategory.Gem ? (byte)1 : (byte)0
                };

                if (((microTickIndex / 10UL) % 3UL) == 0UL && veinsHit == 1)
                {
                    fluxBus?.Emit(CausalFluxQuantum.Create(
                        worldPos,
                        ring01 * 1.6f,
                        6.0f,
                        microTickIndex,
                        CausalFluxKind.BioElectricSomatic,
                        FluxSourcePillarId));
                    EmitEvent(
                        microTickIndex,
                        m.MonolithId,
                        worldPos,
                        ring01,
                        oreFreq,
                        v.Material,
                        ObsidianHarmonicEventKind.OreVeinRinging);
                }
            }
        }

        m.CoupledOreVeinsCount = veinsHit;
        m.OreRingPulse = veinsHit > 0 && maxRing01 >= 0.25f ? (byte)1 : (byte)0;
        if (veinsHit > 0)
        {
            m.OreRingingIntensity01 += (maxRing01 - m.OreRingingIntensity01) * 0.35f;
        }
        else
        {
            m.OreRingingIntensity01 *= 0.96f;
            if (m.OreRingingIntensity01 < 0.005f) m.OreRingingIntensity01 = 0.0f;
        }
    }

    private void EvaluateSympatheticRuneSpireChorus(
        ulong microTickIndex,
        Span<ObsidianMonolithNode> monoliths,
        VoxelWorld? voxelWorld,
        CausalFluxBus? fluxBus)
    {
        for (int i = 0; i < monoliths.Length; i++)
        {
            ref ObsidianMonolithNode a = ref monoliths[i];
            if (!a.IsResonating && a.StrikeMode == ObsidianMalletStrikeMode.Dormant) continue;

            for (int j = i + 1; j < monoliths.Length; j++)
            {
                ref ObsidianMonolithNode b = ref monoliths[j];
                if (!b.IsResonating && b.StrikeMode == ObsidianMalletStrikeMode.Dormant) continue;
                if (a.StandingWaveAmplitude01 < 0.04f && b.StandingWaveAmplitude01 < 0.04f) continue;

                float maxSpan = MathF.Max(a.SignalRangeMeters, b.SignalRangeMeters);
                float distSq = Vector3.DistanceSquared(a.Position, b.Position);
                if (distSq > maxSpan * maxSpan || distSq < 0.25f) continue;

                float dist = MathF.Sqrt(distSq);
                float proximity01 = Math.Clamp(1.0f - (dist / (maxSpan * 1.15f)), 0.12f, 1.0f);

                Vector3 origin = a.Position + new Vector3(0.0f, a.HeightMeters * 0.78f, 0.0f);
                Vector3 target = b.Position + new Vector3(0.0f, b.HeightMeters * 0.78f, 0.0f);

                byte occluded = 0;
                float rockTransmission = 1.0f;
                if (voxelWorld != null)
                {
                    Vector3 dir = Vector3.Normalize(target - origin);
                    if (VoxelRaycast.Cast(voxelWorld, origin, dir, dist, out VoxelRaycastHit hit, hitFluids: false))
                    {
                        if (!hit.Voxel.IsTransparent)
                        {
                            occluded = 1;
                            rockTransmission = 0.52f;
                        }
                    }
                    a.CoupledVoxelsCount++;
                    b.CoupledVoxelsCount++;
                }

                float fHigh = MathF.Max(a.ActiveExcitationFreqHz, b.ActiveExcitationFreqHz);
                float fLow = MathF.Max(1.0f, MathF.Min(a.ActiveExcitationFreqHz, b.ActiveExcitationFreqHz));
                float ratio = fHigh / fLow;
                RuneChorusIntervalKind interval = ClassifyHarmonicInterval(ratio, out float consonance01);

                float clarity01 = Math.Clamp(proximity01 * rockTransmission * consonance01 * 1.15f, 0.0f, 1.0f);
                if (clarity01 < 0.15f) continue;

                // Sympathetic standing-wave energy transfer from higher-amplitude spire to partner
                float rawPhaseErr = a.StandingWavePhaseRad - b.StandingWavePhaseRad;
                while (rawPhaseErr > MathF.PI) rawPhaseErr -= MathF.Tau;
                while (rawPhaseErr < -MathF.PI) rawPhaseErr += MathF.Tau;

                float transferRate = 0.42f * clarity01 * FixedDeltaTime;
                if (a.StandingWaveAmplitude01 > b.StandingWaveAmplitude01 && b.IsMuted == 0 && b.IsFloodedDamped == 0)
                {
                    float delta = (a.StandingWaveAmplitude01 - b.StandingWaveAmplitude01) * transferRate;
                    b.StandingWaveAmplitude01 = Math.Clamp(b.StandingWaveAmplitude01 + delta, 0.0f, 1.0f);
                }
                else if (b.StandingWaveAmplitude01 > a.StandingWaveAmplitude01 && a.IsMuted == 0 && a.IsFloodedDamped == 0)
                {
                    float delta = (b.StandingWaveAmplitude01 - a.StandingWaveAmplitude01) * transferRate;
                    a.StandingWaveAmplitude01 = Math.Clamp(a.StandingWaveAmplitude01 + delta, 0.0f, 1.0f);
                }

                // Sympathetic phase alignment
                float phasePull = rawPhaseErr * 0.045f * clarity01;
                a.StandingWavePhaseRad = (a.StandingWavePhaseRad - phasePull + MathF.Tau) % MathF.Tau;
                b.StandingWavePhaseRad = (b.StandingWavePhaseRad + phasePull + MathF.Tau) % MathF.Tau;

                a.ChorusClarity01 = MathF.Max(a.ChorusClarity01, clarity01);
                b.ChorusClarity01 = MathF.Max(b.ChorusClarity01, clarity01);
                a.ChorusPhaseErrorRad = MathF.Abs(rawPhaseErr);
                b.ChorusPhaseErrorRad = MathF.Abs(rawPhaseErr);
                a.CoupledChorusLinks++;
                b.CoupledChorusLinks++;

                float coupledWatts = MathF.Max(a.AcousticPowerWatts, b.AcousticPowerWatts) * clarity01 * 0.65f;
                if (_chorusLinkCount < MaxChorusLinks)
                {
                    _chorusLinks[_chorusLinkCount++] = new RuneSpireChorusLink
                    {
                        SourceMonolithId = a.MonolithId,
                        TargetMonolithId = b.MonolithId,
                        Origin = origin,
                        TerminalPoint = target,
                        ChorusClarity01 = clarity01,
                        PhaseErrorRad = MathF.Abs(rawPhaseErr),
                        SpanMeters = dist,
                        CoupledGainWatts = coupledWatts,
                        FreqRatio = ratio,
                        IntervalKind = interval,
                        IsActive = 1,
                        IsRockOccluded = occluded,
                        Pad0 = 0
                    };
                }

                if ((microTickIndex % 45UL) == 0UL && clarity01 >= 0.55f && coupledWatts > 0.25f)
                {
                    fluxBus?.Emit(CausalFluxQuantum.Create(
                        (origin + target) * 0.5f,
                        Math.Clamp(coupledWatts * 0.45f, 0.3f, 6.0f),
                        dist * 0.65f,
                        microTickIndex,
                        CausalFluxKind.KineticShockwave,
                        FluxSourcePillarId));
                }
            }
        }
    }

    private int FindMonolithIndex(uint monolithId)
    {
        for (int i = 0; i < _monolithCount; i++)
        {
            if (_monoliths[i].IsActive != 0 && _monoliths[i].MonolithId == monolithId)
            {
                return i;
            }
        }
        return -1;
    }

    private void EmitEvent(
        ulong microTickIndex,
        uint monolithId,
        Vector3 worldPos,
        float magnitude,
        float frequencyHz,
        MaterialId targetMaterial,
        ObsidianHarmonicEventKind kind)
    {
        if (_eventCount >= MaxHarmonicEvents) return;
        _events[_eventCount++] = new ObsidianHarmonicEvent
        {
            MicroTickIndex = microTickIndex,
            MonolithId = monolithId,
            WorldPosition = worldPos,
            Magnitude = magnitude,
            FrequencyHz = frequencyHz,
            TargetMaterial = targetMaterial,
            Kind = kind,
            Reserved = 0
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeObsidianFundamentalFreqHz(
        float heightMeters,
        float tineWidthMeters,
        byte fluteCount,
        float temperingTrimHz,
        float ambientTempK)
    {
        // DF RockObsidian uses StrainAtYield=100 (~7 GPa -> 1641 m/s), whereas volcanic silica glass
        // conducts longitudinal acoustic waves at >= 5100 m/s; floor to physical volcanic-glass speed.
        float cObsidian = MathF.Max(5100.0f, MaterialRegistry.GetProperties(MaterialId.RockObsidian).AcousticSpeedMs);

        float effLen = Math.Max(0.80f, heightMeters * 0.72f);
        float thermalShift = 1.0f + (ObsidianThermalModulusSlopePerK * (ambientTempK - ReferenceCavernTempK));
        float fluteStiffness = 1.0f + ((fluteCount - 4) * 0.018f);
        float rawHz = CantileverBeamShapeFactor * (tineWidthMeters / (effLen * effLen)) * cObsidian * fluteStiffness * thermalShift;
        return Math.Clamp(rawHz + temperingTrimHz, 90.0f, 1200.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ResolveModeOvertoneRatio(ObsidianMalletStrikeMode mode) => mode switch
    {
        ObsidianMalletStrikeMode.HarmonicOvertone => 2.0f,
        ObsidianMalletStrikeMode.ChorusSustain => 1.5f,
        ObsidianMalletStrikeMode.DampedMute => 1.0f,
        _ => 1.0f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static RuneChorusIntervalKind ClassifyHarmonicInterval(float ratio, out float consonance01)
    {
        float dUnison = MathF.Abs(ratio - 1.0f);
        if (dUnison <= 0.06f)
        {
            consonance01 = 1.0f - (dUnison * 4.0f);
            return RuneChorusIntervalKind.Unison;
        }

        float dOctave = MathF.Abs(ratio - 2.0f);
        if (dOctave <= 0.08f)
        {
            consonance01 = 0.96f - (dOctave * 3.5f);
            return RuneChorusIntervalKind.Octave;
        }

        float dFifth = MathF.Abs(ratio - 1.5f);
        if (dFifth <= 0.07f)
        {
            consonance01 = 0.90f - (dFifth * 3.8f);
            return RuneChorusIntervalKind.PerfectFifth;
        }

        float dFourth = MathF.Abs(ratio - 1.3333f);
        if (dFourth <= 0.06f)
        {
            consonance01 = 0.84f - (dFourth * 4.0f);
            return RuneChorusIntervalKind.PerfectFourth;
        }

        consonance01 = 0.24f;
        return RuneChorusIntervalKind.DissonantBeat;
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
