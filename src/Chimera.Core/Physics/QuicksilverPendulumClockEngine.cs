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
/// Dwarven horological watch cadence &amp; rune-chime mode for a <see cref="QuicksilverPendulumClockNode"/>.
/// Backed by <see cref="byte"/> for strict unmanaged struct layout.
/// </summary>
public enum QuicksilverClockCadenceMode : byte
{
    Dormant = 0,
    Watchkeeping = 1,
    RuneSyncMaster = 2,
    ForgeChimeCadence = 3,
    SeismicSentinel = 4
}

/// <summary>
/// Operational mechanical, seismic, and acoustic regime of a <see cref="QuicksilverPendulumClockNode"/>.
/// </summary>
public enum QuicksilverClockOperationalState : byte
{
    Stopped = 0,
    Ticking = 1,
    ChimingBell = 2,
    SeismicDetuned = 3,
    RuneSyncLocked = 4,
    SpringExhausted = 5,
    FloodedOrJammed = 6
}

/// <summary>
/// Unmanaged rune-watch cadence sync link exchanging bronze-bell acoustic phase between two clock towers.
/// Pure C#, 4-byte packed for zero-GC contiguous snapshot transport.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RuneWatchSyncLink
{
    public uint SourceClockId;
    public uint TargetClockId;
    public Vector3 Origin;
    public Vector3 TerminalPoint;
    public float SyncClarity01;
    public float PhaseErrorRad;
    public float SpanMeters;
    public float ChimeResonanceDb;
    public byte IsActive;
    public byte IsRockOccluded;
    public ushort Reserved;

    /// <summary>True when solid cavern rock lies along the inter-tower acoustic path.</summary>
    public readonly bool HasRockOcclusion => IsRockOccluded != 0;
}

/// <summary>
/// Unmanaged state for a dwarven quicksilver-compensated pendulum clock, anchor escapement gear train,
/// torsion-spring counterweight drum, and bronze chime-bell tower.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="QuicksilverPendulumClockEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct QuicksilverPendulumClockNode
{
    public uint ClockId;
    public Vector3 Position;
    public float FacingYawRad;
    public float NominalLengthM;
    public float BobTrimMeters;
    public float QuicksilverFill01;
    public float EffectiveLengthM;
    public float PendulumAngleRad;
    public float PendulumAngularVelRadS;
    public float PendulumAmplitudeRad;
    public float PendulumPhaseRad;
    public float NaturalFrequencyRadS;
    public float EscapementWheelAngleRad;
    public float MinuteHandAngleRad;
    public float HourHandAngleRad;
    public float TorsionWind01;
    public float TorsionTorqueNm;
    public float CounterweightHeight01;
    public float AmbientTempK;
    public float QuicksilverTempK;
    public float ThermalCompensationResidual01;
    public float SeismicTremorIntensity01;
    public float TimingDriftSecPerDay;
    public float ChimeIntervalSec;
    public float ChimeCountdownSec;
    public float BellStrikeTimerSec;
    public float BellVibrationAmplitude01;
    public float BellAcousticPowerWatts;
    public float BellSoundPressureLevelDb;
    public float BellFundamentalFreqHz;
    public float SignalRangeMeters;
    public float RuneSyncPhaseErrorRad;
    public float RuneSyncClarity01;
    public uint EscapementBeatCount;
    public uint ChimeStrikesRemaining;
    public uint TotalChimeCount;
    public int CoupledVoxelsCount;
    public int CoupledSyncLinks;
    public QuicksilverClockCadenceMode CadenceMode;
    public QuicksilverClockOperationalState OperationalState;
    public byte IsActive;
    public byte IsAnchoredInStone;
    public byte IsFloodedOrJammed;
    public byte EscapementTickPulse;
    public byte ChimeStrikePulse;
    public byte Reserved;

    /// <summary>Tower chamber temperature in Celsius.</summary>
    public readonly float AmbientTempC => SimulationConstants.KelvinToCelsius(AmbientTempK);

    /// <summary>Quicksilver bob reservoir temperature in Celsius.</summary>
    public readonly float QuicksilverTempC => SimulationConstants.KelvinToCelsius(QuicksilverTempK);

    /// <summary>True when torsion reserve and clear chamber sustain anchor-escapement oscillation.</summary>
    public readonly bool IsTicking =>
        IsActive != 0 &&
        IsFloodedOrJammed == 0 &&
        TorsionWind01 > QuicksilverPendulumClockEngine.MinOperatingWind01 &&
        CadenceMode != QuicksilverClockCadenceMode.Dormant;

    /// <summary>True while the bronze tower bell is actively ringing from a hammer strike.</summary>
    public readonly bool IsChiming =>
        BellVibrationAmplitude01 > 0.05f || BellStrikeTimerSec > 0.0f;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="QuicksilverPendulumClockEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct QuicksilverPendulumClockSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveClockCount;
    public int TickingClockCount;
    public int ChimingClockCount;
    public int SeismicDetunedCount;
    public int ActiveSyncLinkCount;
    public float MeanTorsionWind01;
    public float MeanQuicksilverTempK;
    public float MeanAbsoluteDriftSecPerDay;
    public float PeakBellLevelDb;
    public float TotalBellAcousticPowerWatts;
    public float GlobalRuneWatchPhaseRad;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class QuicksilverPendulumClockSnapshot
{
    public bool Initialized;
    public QuicksilverPendulumClockSnapshotFrame Frame;
    public readonly QuicksilverPendulumClockNode[] Clocks =
        new QuicksilverPendulumClockNode[QuicksilverPendulumClockEngine.MaxClocks];
    public readonly RuneWatchSyncLink[] SyncLinks =
        new RuneWatchSyncLink[QuicksilverPendulumClockEngine.MaxSyncLinks];
    public int ClockCount;
    public int SyncLinkCount;

    public void CopyFrom(
        in QuicksilverPendulumClockSnapshotFrame frame,
        ReadOnlySpan<QuicksilverPendulumClockNode> sourceClocks,
        ReadOnlySpan<RuneWatchSyncLink> sourceLinks)
    {
        Initialized = true;
        Frame = frame;

        int cCount = Math.Min(sourceClocks.Length, Clocks.Length);
        sourceClocks.Slice(0, cCount).CopyTo(Clocks);
        ClockCount = cCount;

        int lCount = Math.Min(sourceLinks.Length, SyncLinks.Length);
        sourceLinks.Slice(0, lCount).CopyTo(SyncLinks);
        SyncLinkCount = lCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Quicksilver Pendulum Clock, Dwarven Anchor-Escapement Chime,
/// and Torsion-Spring Bell Tower engine.
/// Models Graham-compensated quicksilver bob pendulums, anchor-escapement gear trains,
/// torsion-spring counterweight drums, cavern seismic-tremor detuning, hourly bronze-bell
/// acoustic chimes, and rune-watch cadence synchronization coupled to <see cref="VoxelWorld"/>,
/// <see cref="VolumetricAcousticWaveEngine"/>, <see cref="UnifiedPotentialField"/>, and
/// <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class QuicksilverPendulumClockEngine
{
    public const int MaxClocks = 16;
    public const int MaxSyncLinks = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float ReferenceCavernTempK = 293.15f;
    public const float MinCavernTempK = 230.0f;
    public const float MaxCavernTempK = 560.0f;
    public const float GravityMps2 = 9.81f;

    public const float DefaultNominalLengthM = 1.24f;
    public const float MinNominalLengthM = 0.65f;
    public const float MaxNominalLengthM = 2.60f;
    public const float MaxBobTrimM = 0.12f;
    public const float OptimalQuicksilverFill01 = 0.82f;

    public const float TargetPendulumAmplitudeRad = 0.165f;
    public const float MinOperatingWind01 = 0.015f;
    public const float MaxTorsionTorqueNm = 48.0f;
    public const float DefaultChimeIntervalSec = 18.0f;
    public const float MinChimeIntervalSec = 4.0f;
    public const float MaxChimeIntervalSec = 120.0f;
    public const float DefaultBellFreqHz = 293.66f;
    public const float MinBellFreqHz = 146.83f;
    public const float MaxBellFreqHz = 587.33f;
    public const float DefaultSignalRangeMeters = 32.0f;
    public const float MinSignalRangeMeters = 10.0f;
    public const float MaxSignalRangeMeters = 72.0f;

    // Graham temperature-compensation physical constants (bronze rod + quicksilver vessel)
    private const float BronzeRodLinearAlphaPerK = 1.65e-5f;
    private const float QuicksilverVolBetaPerK = 1.81e-4f;
    private const float VesselRadialAlphaPerK = 1.15e-5f;
    private const float QuicksilverColumnHeightM = 0.259f;
    private const float EscapeWheelTeethCount = 30.0f;
    private const float SecondsPerDay = 86400.0f;
    private const float AcousticReferencePowerWatts = 1.0e-12f;
    private const float BellStrikeCooldownSpacingSec = 1.10f;
    private const float BellRingDecayRatePerSec = 1.35f;
    private const float RuneSyncCycleSeconds = 12.0f;
    private const byte FluxSourcePillarId = 17;

    private readonly QuicksilverPendulumClockNode[] _clocks = new QuicksilverPendulumClockNode[MaxClocks];
    private readonly RuneWatchSyncLink[] _syncLinks = new RuneWatchSyncLink[MaxSyncLinks];
    private readonly float[] _bellStrikeSpacingTimers = new float[MaxClocks];
    private readonly byte[] _previousAngleSigns = new byte[MaxClocks];
    private int _clockCount;
    private int _syncLinkCount;
    private uint _nextClockId = 1u;
    private float _globalRuneWatchPhaseOffsetRad;
    private QuicksilverPendulumClockSnapshotFrame _latestFrame;

    private readonly QuicksilverPendulumClockSnapshot _backBufferA = new();
    private readonly QuicksilverPendulumClockSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<QuicksilverPendulumClockSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private VolumetricAcousticWaveEngine? _acousticEngine;
    private Vector3 _acousticGridAnchorWorld;

    public QuicksilverPendulumClockEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<QuicksilverPendulumClockSnapshot>(_backBufferA);
    }

    public int ClockCount => _clockCount;
    public int SyncLinkCount => _syncLinkCount;
    public float GlobalRuneWatchPhaseOffsetRad => _globalRuneWatchPhaseOffsetRad;
    public Vector3 AcousticGridAnchorWorld => _acousticGridAnchorWorld;
    public ref readonly QuicksilverPendulumClockSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<QuicksilverPendulumClockNode> Clocks => _clocks.AsSpan(0, _clockCount);
    public ReadOnlySpan<RuneWatchSyncLink> SyncLinks => _syncLinks.AsSpan(0, _syncLinkCount);
    public DoubleBufferedSnapshot<QuicksilverPendulumClockSnapshot> SnapshotBuffer => _snapshotBuffer;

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
        Array.Clear(_clocks, 0, _clocks.Length);
        Array.Clear(_syncLinks, 0, _syncLinks.Length);
        Array.Clear(_bellStrikeSpacingTimers, 0, _bellStrikeSpacingTimers.Length);
        Array.Clear(_previousAngleSigns, 0, _previousAngleSigns.Length);
        _clockCount = 0;
        _syncLinkCount = 0;
        _nextClockId = 1u;
        _globalRuneWatchPhaseOffsetRad = 0.0f;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<QuicksilverPendulumClockNode>.Empty,
            ReadOnlySpan<RuneWatchSyncLink>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<QuicksilverPendulumClockNode>.Empty,
            ReadOnlySpan<RuneWatchSyncLink>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterClock(
        Vector3 position,
        float facingYawRad = 0.0f,
        float nominalLengthM = DefaultNominalLengthM,
        float quicksilverFill01 = OptimalQuicksilverFill01,
        float initialWind01 = 0.85f,
        float bellFundamentalFreqHz = DefaultBellFreqHz,
        QuicksilverClockCadenceMode cadenceMode = QuicksilverClockCadenceMode.Watchkeeping,
        float chimeIntervalSec = DefaultChimeIntervalSec,
        float signalRangeMeters = DefaultSignalRangeMeters)
    {
        if (_clockCount >= MaxClocks) return 0u;
        if (!IsFiniteVector(position)) return 0u;

        float safeYaw = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f;
        float safeLength = float.IsFinite(nominalLengthM)
            ? Math.Clamp(nominalLengthM, MinNominalLengthM, MaxNominalLengthM)
            : DefaultNominalLengthM;
        float safeHgFill = float.IsFinite(quicksilverFill01)
            ? Math.Clamp(quicksilverFill01, 0.0f, 1.0f)
            : OptimalQuicksilverFill01;
        float safeWind = float.IsFinite(initialWind01)
            ? Math.Clamp(initialWind01, 0.0f, 1.0f)
            : 0.85f;
        float safeBellFreq = float.IsFinite(bellFundamentalFreqHz)
            ? Math.Clamp(bellFundamentalFreqHz, MinBellFreqHz, MaxBellFreqHz)
            : DefaultBellFreqHz;
        float safeChimeInterval = float.IsFinite(chimeIntervalSec)
            ? Math.Clamp(chimeIntervalSec, MinChimeIntervalSec, MaxChimeIntervalSec)
            : DefaultChimeIntervalSec;
        float safeRange = float.IsFinite(signalRangeMeters)
            ? Math.Clamp(signalRangeMeters, MinSignalRangeMeters, MaxSignalRangeMeters)
            : DefaultSignalRangeMeters;

        uint id = _nextClockId++;
        int idx = _clockCount;
        float initialAngle = TargetPendulumAmplitudeRad * 0.82f * ((id & 1u) == 0u ? -1.0f : 1.0f);
        float omega0 = MathF.Sqrt(GravityMps2 / safeLength);

        ref QuicksilverPendulumClockNode clock = ref _clocks[idx];
        clock = new QuicksilverPendulumClockNode
        {
            ClockId = id,
            Position = position,
            FacingYawRad = safeYaw,
            NominalLengthM = safeLength,
            BobTrimMeters = 0.0f,
            QuicksilverFill01 = safeHgFill,
            EffectiveLengthM = safeLength,
            PendulumAngleRad = initialAngle,
            PendulumAngularVelRadS = 0.0f,
            PendulumAmplitudeRad = MathF.Abs(initialAngle),
            PendulumPhaseRad = initialAngle >= 0.0f ? 0.0f : MathF.PI,
            NaturalFrequencyRadS = omega0,
            EscapementWheelAngleRad = 0.0f,
            MinuteHandAngleRad = (id * 0.65f) % MathF.Tau,
            HourHandAngleRad = (id * 0.42f) % MathF.Tau,
            TorsionWind01 = safeWind,
            TorsionTorqueNm = safeWind * MaxTorsionTorqueNm,
            CounterweightHeight01 = safeWind,
            AmbientTempK = ReferenceCavernTempK,
            QuicksilverTempK = ReferenceCavernTempK,
            ThermalCompensationResidual01 = ComputeThermalCompensationResidual(safeLength, safeHgFill),
            SeismicTremorIntensity01 = 0.0f,
            TimingDriftSecPerDay = 0.0f,
            ChimeIntervalSec = safeChimeInterval,
            ChimeCountdownSec = safeChimeInterval * 0.55f,
            BellStrikeTimerSec = 0.0f,
            BellVibrationAmplitude01 = 0.0f,
            BellAcousticPowerWatts = 0.0f,
            BellSoundPressureLevelDb = 0.0f,
            BellFundamentalFreqHz = safeBellFreq,
            SignalRangeMeters = safeRange,
            RuneSyncPhaseErrorRad = 0.0f,
            RuneSyncClarity01 = 0.0f,
            EscapementBeatCount = 0u,
            ChimeStrikesRemaining = 0u,
            TotalChimeCount = 0u,
            CoupledVoxelsCount = 0,
            CoupledSyncLinks = 0,
            CadenceMode = cadenceMode,
            OperationalState = safeWind > MinOperatingWind01 && cadenceMode != QuicksilverClockCadenceMode.Dormant
                ? QuicksilverClockOperationalState.Ticking
                : QuicksilverClockOperationalState.Stopped,
            IsActive = 1,
            IsAnchoredInStone = 1,
            IsFloodedOrJammed = 0,
            EscapementTickPulse = 0,
            ChimeStrikePulse = 0,
            Reserved = 0
        };

        _bellStrikeSpacingTimers[idx] = 0.0f;
        _previousAngleSigns[idx] = initialAngle >= 0.0f ? (byte)1 : (byte)2;
        _clockCount++;
        return id;
    }

    public bool WindTorsionSpring(uint clockId, float windDelta01 = 0.45f)
    {
        if (!float.IsFinite(windDelta01)) return false;
        int idx = FindClockIndex(clockId);
        if (idx < 0) return false;

        ref QuicksilverPendulumClockNode clock = ref _clocks[idx];
        clock.TorsionWind01 = Math.Clamp(clock.TorsionWind01 + windDelta01, 0.0f, 1.0f);
        clock.CounterweightHeight01 = clock.TorsionWind01;
        clock.TorsionTorqueNm = clock.TorsionWind01 * MaxTorsionTorqueNm;

        // Winding kicks the anchor escapement if the pendulum had coasted to a halt
        if (clock.TorsionWind01 > MinOperatingWind01 &&
            clock.CadenceMode != QuicksilverClockCadenceMode.Dormant &&
            clock.IsFloodedOrJammed == 0 &&
            MathF.Abs(clock.PendulumAngleRad) < 0.02f &&
            MathF.Abs(clock.PendulumAngularVelRadS) < 0.04f)
        {
            clock.PendulumAngleRad = TargetPendulumAmplitudeRad * 0.65f;
        }

        return true;
    }

    public bool StrikeChimeBell(uint clockId, float hammerIntensity01 = 1.0f, uint chimeCount = 1u)
    {
        if (!float.IsFinite(hammerIntensity01)) return false;
        int idx = FindClockIndex(clockId);
        if (idx < 0) return false;

        ref QuicksilverPendulumClockNode clock = ref _clocks[idx];
        if (clock.IsFloodedOrJammed != 0) return false;

        uint safeCount = Math.Clamp(chimeCount, 1u, 12u);
        float safeIntensity = Math.Clamp(hammerIntensity01, 0.15f, 1.0f);

        clock.ChimeStrikesRemaining = Math.Max(clock.ChimeStrikesRemaining, safeCount - 1u);
        _bellStrikeSpacingTimers[idx] = BellStrikeCooldownSpacingSec;
        TriggerImmediateBellStrike(ref clock, safeIntensity);
        return true;
    }

    public bool AdjustPendulumBob(uint clockId, float bobTrimMeters, float quicksilverFill01 = -1.0f)
    {
        if (!float.IsFinite(bobTrimMeters)) return false;
        int idx = FindClockIndex(clockId);
        if (idx < 0) return false;

        ref QuicksilverPendulumClockNode clock = ref _clocks[idx];
        clock.BobTrimMeters = Math.Clamp(bobTrimMeters, -MaxBobTrimM, MaxBobTrimM);

        if (float.IsFinite(quicksilverFill01) && quicksilverFill01 >= 0.0f)
        {
            clock.QuicksilverFill01 = Math.Clamp(quicksilverFill01, 0.0f, 1.0f);
            clock.ThermalCompensationResidual01 =
                ComputeThermalCompensationResidual(clock.NominalLengthM, clock.QuicksilverFill01);
        }

        return true;
    }

    public bool SetWatchCadenceMode(uint clockId, QuicksilverClockCadenceMode cadenceMode)
    {
        int idx = FindClockIndex(clockId);
        if (idx < 0) return false;

        _clocks[idx].CadenceMode = cadenceMode;
        return true;
    }

    public bool SetChimeIntervalSeconds(uint clockId, float intervalSec)
    {
        if (!float.IsFinite(intervalSec)) return false;
        int idx = FindClockIndex(clockId);
        if (idx < 0) return false;

        float clamped = Math.Clamp(intervalSec, MinChimeIntervalSec, MaxChimeIntervalSec);
        _clocks[idx].ChimeIntervalSec = clamped;
        if (_clocks[idx].ChimeCountdownSec > clamped)
        {
            _clocks[idx].ChimeCountdownSec = clamped;
        }
        return true;
    }

    public bool TryGetClock(uint clockId, out QuicksilverPendulumClockNode clock)
    {
        int idx = FindClockIndex(clockId);
        if (idx < 0)
        {
            clock = default;
            return false;
        }

        clock = _clocks[idx];
        return true;
    }

    private int FindClockIndex(uint clockId)
    {
        for (int i = 0; i < _clockCount; i++)
        {
            if (_clocks[i].ClockId == clockId) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Analytical Horology & Graham Quicksilver Thermal Compensation
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeRuneWatchPhase(ulong microTickIndex, float phaseOffsetRad)
    {
        double elapsedSec = microTickIndex * (double)FixedDeltaTime;
        double raw = (elapsedSec * (Math.PI * 2.0 / RuneSyncCycleSeconds)) + phaseOffsetRad;
        double wrapped = raw % (Math.PI * 2.0);
        if (wrapped < 0.0) wrapped += Math.PI * 2.0;
        return (float)wrapped;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeThermalCompensationResidual(float nominalLengthM, float quicksilverFill01)
    {
        float rodExpansionPerK = Math.Clamp(nominalLengthM, MinNominalLengthM, MaxNominalLengthM) * BronzeRodLinearAlphaPerK;
        float hgRisePerK = 0.5f * QuicksilverColumnHeightM *
                           (QuicksilverVolBetaPerK - (2.0f * VesselRadialAlphaPerK)) *
                           (Math.Clamp(quicksilverFill01, 0.0f, 1.0f) / OptimalQuicksilverFill01);
        float netPerK = MathF.Abs(rodExpansionPerK - hgRisePerK);
        return Math.Clamp(netPerK / MathF.Max(1.0e-6f, rodExpansionPerK), 0.0f, 2.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCompensatedEffectiveLengthM(
        float nominalLengthM,
        float bobTrimMeters,
        float quicksilverFill01,
        float rodTempK,
        float quicksilverTempK)
    {
        float safeNom = Math.Clamp(float.IsFinite(nominalLengthM) ? nominalLengthM : DefaultNominalLengthM, MinNominalLengthM, MaxNominalLengthM);
        float safeTrim = Math.Clamp(float.IsFinite(bobTrimMeters) ? bobTrimMeters : 0.0f, -MaxBobTrimM, MaxBobTrimM);
        float safeFill = Math.Clamp(float.IsFinite(quicksilverFill01) ? quicksilverFill01 : OptimalQuicksilverFill01, 0.0f, 1.0f);
        float safeRodT = Math.Clamp(float.IsFinite(rodTempK) ? rodTempK : ReferenceCavernTempK, MinCavernTempK, MaxCavernTempK);
        float safeHgT = Math.Clamp(float.IsFinite(quicksilverTempK) ? quicksilverTempK : ReferenceCavernTempK, MinCavernTempK, MaxCavernTempK);

        float deltaRod = safeNom * BronzeRodLinearAlphaPerK * (safeRodT - ReferenceCavernTempK);
        float deltaHg = 0.5f * QuicksilverColumnHeightM *
                        (QuicksilverVolBetaPerK - (2.0f * VesselRadialAlphaPerK)) *
                        (safeHgT - ReferenceCavernTempK) *
                        (safeFill / OptimalQuicksilverFill01);

        return Math.Clamp(safeNom + safeTrim + deltaRod - deltaHg, 0.35f, 3.20f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeTimingDriftSecPerDay(float nominalLengthM, float effectiveLengthM, float seismicTremor01)
    {
        float safeNom = MathF.Max(0.25f, nominalLengthM);
        float safeEff = MathF.Max(0.25f, effectiveLengthM);
        float periodRatio = MathF.Sqrt(safeEff / safeNom);
        // Longer effective length slows the clock (negative seconds/day); seismic tremor adds erratic lag
        float lengthDriftSec = ((1.0f / periodRatio) - 1.0f) * SecondsPerDay;
        float seismicLagSec = -Math.Clamp(seismicTremor01, 0.0f, 1.0f) * 42.0f;
        return lengthDriftSec + seismicLagSec;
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
        // Law I: fixed 60 Hz deterministic tick cadence regardless of caller frame jitter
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

        float globalRunePhaseRad = ComputeRuneWatchPhase(microTickIndex, _globalRuneWatchPhaseOffsetRad);
        Span<QuicksilverPendulumClockNode> clocks = _clocks.AsSpan(0, _clockCount);

        // Pass 1: Sample chamber environment, thermal quicksilver lag, seismic tremor, pendulum-escapement ODE, and bronze bell chimes
        for (int i = 0; i < clocks.Length; i++)
        {
            ref QuicksilverPendulumClockNode clock = ref clocks[i];
            if (clock.IsActive == 0) continue;

            clock.CoupledVoxelsCount = 0;
            clock.CoupledSyncLinks = 0;
            bool hadExternalStrikePulse = clock.ChimeStrikePulse != 0;
            clock.EscapementTickPulse = 0;
            clock.ChimeStrikePulse = 0;

            float sampledTempSumK = 0.0f;
            float sampledTempCount = 0.0f;
            float seismicEnergyAccum = 0.0f;
            bool anchoredInStone = voxelWorld == null;
            bool chamberFlooded = false;

            if (voxelWorld != null)
            {
                int bx = (int)MathF.Floor(clock.Position.X);
                int by = (int)MathF.Floor(clock.Position.Y);
                int bz = (int)MathF.Floor(clock.Position.Z);

                Voxel foundationVoxel = voxelWorld.GetVoxel(bx, by - 1, bz);
                clock.CoupledVoxelsCount++;
                if (foundationVoxel.IsSolid)
                {
                    MaterialCategory cat = MaterialRegistry.GetProperties(foundationVoxel.Material).Category;
                    anchoredInStone =
                        cat == MaterialCategory.IgneousIntrusiveRock ||
                        cat == MaterialCategory.IgneousExtrusiveRock ||
                        cat == MaterialCategory.MetamorphicRock ||
                        cat == MaterialCategory.SedimentaryRock ||
                        cat == MaterialCategory.Metal;
                }
                if (foundationVoxel.IsFluid && foundationVoxel.FluidDepth1To7 >= 4)
                {
                    chamberFlooded = true;
                }

                // Sample pendulum shaft voxels & perimeter rock temperature/flooding without hardcoded MaterialId ternaries
                uint slotMix = (uint)(microTickIndex + (ulong)(clock.ClockId * 7U));
                for (int s = 0; s < 4; s++)
                {
                    GetDeterministicSampleOffset((int)((slotMix + (uint)s) & 7U), 1, out int ox, out int oz);
                    int sy = by + (s % 3);
                    Voxel v = voxelWorld.GetVoxel(bx + ox, sy, bz + oz);
                    clock.CoupledVoxelsCount++;

                    if (v.TemperatureK > 0)
                    {
                        sampledTempSumK += Math.Clamp((float)v.TemperatureK, MinCavernTempK, MaxCavernTempK);
                        sampledTempCount += 1.0f;
                    }

                    if (v.IsFluid && v.FluidDepth1To7 >= 5)
                    {
                        RawMaterialProperties matProps = MaterialRegistry.GetProperties(v.Material);
                        if (matProps.Category == MaterialCategory.Liquid && v.TemperatureK < 450)
                        {
                            chamberFlooded = true;
                        }
                    }
                }
            }

            if (unifiedField != null)
            {
                int bx = (int)MathF.Floor(clock.Position.X);
                int by = (int)MathF.Floor(clock.Position.Y);
                int bz = (int)MathF.Floor(clock.Position.Z);

                for (int s = 0; s < 4; s++)
                {
                    GetDeterministicSampleOffset(s * 2, 1, out int ox, out int oz);
                    if (unifiedField.TryGetCell(bx + ox, by - 1, bz + oz, out UnifiedCellState cell))
                    {
                        clock.CoupledVoxelsCount++;
                        if (float.IsFinite(cell.TemperatureKelvin))
                        {
                            sampledTempSumK += Math.Clamp(cell.TemperatureKelvin, MinCavernTempK, MaxCavernTempK);
                            sampledTempCount += 1.0f;
                        }

                        float waveAmp = float.IsFinite(cell.SeismicWaveAmplitude) ? MathF.Abs(cell.SeismicWaveAmplitude) : 0.0f;
                        float waveVel = float.IsFinite(cell.SeismicWaveVelocity) ? MathF.Abs(cell.SeismicWaveVelocity) : 0.0f;
                        float fracture = float.IsFinite(cell.FractureDamage01) ? Math.Clamp(cell.FractureDamage01, 0.0f, 1.0f) : 0.0f;
                        float stressNorm = float.IsFinite(cell.ElasticStressPa) ? MathF.Min(1.0f, MathF.Abs(cell.ElasticStressPa) / 8.0e5f) : 0.0f;
                        seismicEnergyAccum += (waveAmp * 1.4f) + (waveVel * 0.45f) + (fracture * 0.35f) + (stressNorm * 0.25f);

                        if (float.IsFinite(cell.WaterMassKg) && cell.WaterMassKg > 550.0f)
                        {
                            chamberFlooded = true;
                        }
                    }
                }
            }

            if (fluxBus != null)
            {
                float seismicFlux = fluxBus.Sample(clock.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                float caveInFlux = fluxBus.Sample(clock.Position, CausalFluxKind.StructuralCaveIn, microTickIndex);
                float shockFlux = fluxBus.Sample(clock.Position, CausalFluxKind.KineticShockwave, microTickIndex);
                float thermalFlux = fluxBus.Sample(clock.Position, CausalFluxKind.Thermal, microTickIndex);

                if (float.IsFinite(seismicFlux) && seismicFlux > 0.0f) seismicEnergyAccum += seismicFlux * 0.28f;
                if (float.IsFinite(caveInFlux) && caveInFlux > 0.0f) seismicEnergyAccum += caveInFlux * 0.42f;
                if (float.IsFinite(shockFlux) && shockFlux > 0.0f) seismicEnergyAccum += shockFlux * 0.14f;
                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    sampledTempSumK += Math.Clamp(ReferenceCavernTempK + (thermalFlux * 22.0f), MinCavernTempK, MaxCavernTempK);
                    sampledTempCount += 1.0f;
                }
            }

            float targetAmbientTempK = sampledTempCount > 0.0f
                ? Math.Clamp(sampledTempSumK / sampledTempCount, MinCavernTempK, MaxCavernTempK)
                : ReferenceCavernTempK;

            clock.AmbientTempK += (targetAmbientTempK - clock.AmbientTempK) * 0.08f;
            // Liquid quicksilver has slightly higher thermal lag than the thin bronze suspension rod
            clock.QuicksilverTempK += (clock.AmbientTempK - clock.QuicksilverTempK) * 0.035f;

            float targetTremor01 = Math.Clamp(seismicEnergyAccum * 0.38f, 0.0f, 1.0f);
            clock.SeismicTremorIntensity01 += (targetTremor01 - clock.SeismicTremorIntensity01) * 0.22f;

            clock.IsAnchoredInStone = anchoredInStone ? (byte)1 : (byte)0;
            clock.IsFloodedOrJammed = chamberFlooded ? (byte)1 : (byte)0;

            // Compute Graham temperature-compensated effective pendulum length
            clock.EffectiveLengthM = ComputeCompensatedEffectiveLengthM(
                clock.NominalLengthM,
                clock.BobTrimMeters,
                clock.QuicksilverFill01,
                clock.AmbientTempK,
                clock.QuicksilverTempK);
            clock.ThermalCompensationResidual01 =
                ComputeThermalCompensationResidual(clock.NominalLengthM, clock.QuicksilverFill01);
            clock.NaturalFrequencyRadS = MathF.Sqrt(GravityMps2 / MathF.Max(0.25f, clock.EffectiveLengthM));
            clock.TimingDriftSecPerDay = ComputeTimingDriftSecPerDay(
                clock.NominalLengthM,
                clock.EffectiveLengthM,
                clock.SeismicTremorIntensity01);

            bool canRun = clock.IsFloodedOrJammed == 0 &&
                          clock.CadenceMode != QuicksilverClockCadenceMode.Dormant &&
                          clock.TorsionWind01 > MinOperatingWind01;

            // Pendulum ODE + anchor escapement & torsion-spring counterweight discharge
            float damping = clock.IsFloodedOrJammed != 0 ? 3.80f : 0.055f;
            float tremorAccel = clock.SeismicTremorIntensity01 > 0.01f
                ? (clock.SeismicTremorIntensity01 * 1.45f * MathF.Sin((microTickIndex * 0.43f) + (clock.ClockId * 1.9f))) /
                  MathF.Max(0.45f, clock.EffectiveLengthM)
                : 0.0f;

            float angularAccel = -(clock.NaturalFrequencyRadS * clock.NaturalFrequencyRadS) * MathF.Sin(clock.PendulumAngleRad)
                                 - (damping * clock.PendulumAngularVelRadS)
                                 + tremorAccel;

            clock.PendulumAngularVelRadS = Math.Clamp(clock.PendulumAngularVelRadS + (angularAccel * FixedDeltaTime), -3.5f, 3.5f);
            clock.PendulumAngleRad = Math.Clamp(clock.PendulumAngleRad + (clock.PendulumAngularVelRadS * FixedDeltaTime), -0.75f, 0.75f);

            float instantAmp = MathF.Sqrt(
                (clock.PendulumAngleRad * clock.PendulumAngleRad) +
                ((clock.PendulumAngularVelRadS * clock.PendulumAngularVelRadS) /
                 MathF.Max(0.1f, clock.NaturalFrequencyRadS * clock.NaturalFrequencyRadS)));
            clock.PendulumAmplitudeRad += (instantAmp - clock.PendulumAmplitudeRad) * 0.12f;

            // Phase in [0..Tau)
            float phaseRaw = MathF.Atan2(-clock.PendulumAngularVelRadS / MathF.Max(0.1f, clock.NaturalFrequencyRadS), clock.PendulumAngleRad);
            if (phaseRaw < 0.0f) phaseRaw += MathF.Tau;
            clock.PendulumPhaseRad = phaseRaw;

            // Detect zero-crossing for anchor-escapement tooth release
            byte newSign = clock.PendulumAngleRad >= 0.0f ? (byte)1 : (byte)2;
            bool crossedZero = _previousAngleSigns[i] != 0 && newSign != _previousAngleSigns[i];
            _previousAngleSigns[i] = newSign;

            if (canRun && crossedZero && MathF.Abs(clock.PendulumAngularVelRadS) > 0.025f)
            {
                clock.EscapementTickPulse = 1;
                clock.EscapementBeatCount++;

                // Advance 30-tooth escape wheel by half a tooth pitch per beat (1/60 revolution)
                float toothStepRad = MathF.Tau / (EscapeWheelTeethCount * 2.0f);
                clock.EscapementWheelAngleRad = (clock.EscapementWheelAngleRad + toothStepRad) % MathF.Tau;
                clock.MinuteHandAngleRad = (clock.MinuteHandAngleRad + (toothStepRad / 12.0f)) % MathF.Tau;
                clock.HourHandAngleRad = (clock.HourHandAngleRad + (toothStepRad / 144.0f)) % MathF.Tau;

                // Anchor pallet impulse from torsion-spring counterweight drum restores swing amplitude
                float ampDeficit = MathF.Max(0.0f, TargetPendulumAmplitudeRad - clock.PendulumAmplitudeRad);
                float impulseSign = clock.PendulumAngularVelRadS >= 0.0f ? 1.0f : -1.0f;
                float springFactor = Math.Clamp(clock.TorsionWind01 / 0.25f, 0.25f, 1.0f);
                float escapementKick = impulseSign * ((0.032f + (ampDeficit * 1.15f)) * springFactor);
                clock.PendulumAngularVelRadS = Math.Clamp(clock.PendulumAngularVelRadS + escapementKick, -2.5f, 2.5f);

                // Draw mechanical energy from torsion drum (~1200 beats per full wind)
                float windDrain = 0.00085f * (1.0f + (0.25f * clock.SeismicTremorIntensity01));
                clock.TorsionWind01 = MathF.Max(0.0f, clock.TorsionWind01 - windDrain);
                clock.CounterweightHeight01 = clock.TorsionWind01;
                clock.TorsionTorqueNm = clock.TorsionWind01 * MaxTorsionTorqueNm;

                // Advance hourly bronze-bell chime countdown per actual escapement beat
                float beatSec = MathF.PI / MathF.Max(0.5f, clock.NaturalFrequencyRadS);
                float cadenceScale = clock.CadenceMode == QuicksilverClockCadenceMode.ForgeChimeCadence ? 1.6f : 1.0f;
                clock.ChimeCountdownSec -= beatSec * cadenceScale;
            }
            else if (!canRun)
            {
                clock.TorsionTorqueNm = clock.TorsionWind01 * MaxTorsionTorqueNm;
            }

            // SeismicSentinel mode triggers urgent warning chimes on heavy tremors
            if (canRun &&
                clock.CadenceMode == QuicksilverClockCadenceMode.SeismicSentinel &&
                clock.SeismicTremorIntensity01 >= 0.36f &&
                clock.ChimeStrikesRemaining == 0u &&
                clock.BellStrikeTimerSec <= 0.15f)
            {
                clock.ChimeStrikesRemaining = 2u;
                _bellStrikeSpacingTimers[i] = BellStrikeCooldownSpacingSec;
                TriggerImmediateBellStrike(ref clock, Math.Clamp(0.65f + (clock.SeismicTremorIntensity01 * 0.35f), 0.15f, 1.0f));
            }

            // Scheduled hourly bronze-bell chime release
            if (canRun && clock.ChimeCountdownSec <= 0.0f)
            {
                clock.ChimeCountdownSec += clock.ChimeIntervalSec;
                uint watchStrikes = (uint)(((clock.TotalChimeCount % 4u) + 1u));
                clock.ChimeStrikesRemaining = Math.Max(clock.ChimeStrikesRemaining, watchStrikes - 1u);
                _bellStrikeSpacingTimers[i] = BellStrikeCooldownSpacingSec;
                TriggerImmediateBellStrike(ref clock, 0.92f);
            }

            // Sequential multi-strike bell hammer spacing
            if (clock.ChimeStrikesRemaining > 0u && clock.IsFloodedOrJammed == 0)
            {
                _bellStrikeSpacingTimers[i] -= FixedDeltaTime;
                if (_bellStrikeSpacingTimers[i] <= 0.0f)
                {
                    clock.ChimeStrikesRemaining--;
                    _bellStrikeSpacingTimers[i] = BellStrikeCooldownSpacingSec;
                    TriggerImmediateBellStrike(ref clock, 0.86f);
                }
            }

            // Decay bronze-bell ring acoustic power & SPL
            if (clock.BellStrikeTimerSec > 0.0f)
            {
                clock.BellStrikeTimerSec = MathF.Max(0.0f, clock.BellStrikeTimerSec - FixedDeltaTime);
            }
            if (clock.BellVibrationAmplitude01 > 0.0005f)
            {
                float decay = MathF.Exp(-BellRingDecayRatePerSec * FixedDeltaTime);
                clock.BellVibrationAmplitude01 *= decay;
                if (clock.BellVibrationAmplitude01 < 0.001f) clock.BellVibrationAmplitude01 = 0.0f;
            }

            if (clock.BellVibrationAmplitude01 > 0.0f && clock.IsFloodedOrJammed == 0)
            {
                float ampSq = clock.BellVibrationAmplitude01 * clock.BellVibrationAmplitude01;
                clock.BellAcousticPowerWatts = 6.5f * ampSq;
                clock.BellSoundPressureLevelDb = clock.BellAcousticPowerWatts > AcousticReferencePowerWatts
                    ? Math.Clamp(10.0f * MathF.Log10(clock.BellAcousticPowerWatts / AcousticReferencePowerWatts), 0.0f, 134.0f)
                    : 0.0f;
            }
            else
            {
                clock.BellAcousticPowerWatts = 0.0f;
                clock.BellSoundPressureLevelDb = 0.0f;
            }

            // Couple acoustic chimes & escapement tremors to VolumetricAcousticWaveEngine, UnifiedPotentialField, and CausalFluxBus
            if (clock.BellAcousticPowerWatts > 0.02f && acousticEngine != null && (microTickIndex % 4UL) == 0UL)
            {
                int gx = (int)MathF.Floor(clock.Position.X - _acousticGridAnchorWorld.X) + (acousticEngine.DimX / 2);
                int gy = (int)MathF.Floor(clock.Position.Y + 3.0f - _acousticGridAnchorWorld.Y) + (acousticEngine.DimY / 2);
                int gz = (int)MathF.Floor(clock.Position.Z - _acousticGridAnchorWorld.Z) + (acousticEngine.DimZ / 2);
                if (gx >= 0 && gx < acousticEngine.DimX &&
                    gy >= 0 && gy < acousticEngine.DimY &&
                    gz >= 0 && gz < acousticEngine.DimZ)
                {
                    float impulsePa = Math.Clamp(MathF.Sqrt(clock.BellAcousticPowerWatts) * 1.65f, 0.05f, 42.0f);
                    acousticEngine.InjectImpulse(gx, gy, gz, impulsePa);
                }
            }

            if (clock.ChimeStrikePulse != 0 || hadExternalStrikePulse)
            {
                if (unifiedField != null)
                {
                    int ux = (int)MathF.Floor(clock.Position.X);
                    int uy = (int)MathF.Floor(clock.Position.Y);
                    int uz = (int)MathF.Floor(clock.Position.Z);
                    unifiedField.AccumulateStressImpulse(ux, uy, uz, 2.8f * clock.BellVibrationAmplitude01);
                }

                if (fluxBus != null)
                {
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        clock.Position + new Vector3(0.0f, 3.2f, 0.0f),
                        Math.Clamp(3.6f * clock.BellVibrationAmplitude01, 0.4f, 10.0f),
                        clock.SignalRangeMeters,
                        microTickIndex,
                        CausalFluxKind.KineticShockwave,
                        FluxSourcePillarId));
                }
            }
        }

        // Pass 2: Rune-Watch Cadence Synchronization between nearby ticking clock towers
        _syncLinkCount = 0;
        for (int i = 0; i < clocks.Length; i++)
        {
            ref QuicksilverPendulumClockNode a = ref clocks[i];
            if (!a.IsTicking) continue;

            for (int j = i + 1; j < clocks.Length; j++)
            {
                ref QuicksilverPendulumClockNode b = ref clocks[j];
                if (!b.IsTicking) continue;

                float maxSpan = MathF.Max(a.SignalRangeMeters, b.SignalRangeMeters);
                float distSq = Vector3.DistanceSquared(a.Position, b.Position);
                if (distSq > maxSpan * maxSpan || distSq < 0.25f) continue;

                float dist = MathF.Sqrt(distSq);
                float proximity01 = Math.Clamp(1.0f - (dist / (maxSpan * 1.15f)), 0.10f, 1.0f);

                byte occluded = 0;
                float rockTransmission = 1.0f;
                Vector3 origin = a.Position + new Vector3(0.0f, 3.4f, 0.0f);
                Vector3 target = b.Position + new Vector3(0.0f, 3.4f, 0.0f);

                if (voxelWorld != null)
                {
                    Vector3 dir = Vector3.Normalize(target - origin);
                    if (VoxelRaycast.Cast(voxelWorld, origin, dir, dist, out VoxelRaycastHit hit, hitFluids: false))
                    {
                        if (!hit.Voxel.IsTransparent)
                        {
                            occluded = 1;
                            rockTransmission = 0.48f;
                        }
                    }
                    a.CoupledVoxelsCount++;
                    b.CoupledVoxelsCount++;
                }

                float clarity01 = Math.Clamp(proximity01 * rockTransmission * 1.12f, 0.0f, 1.0f);
                if (clarity01 <= 0.12f) continue;

                // Wrapped phase error between pendulum oscillations
                float rawError = a.PendulumPhaseRad - b.PendulumPhaseRad;
                while (rawError > MathF.PI) rawError -= MathF.Tau;
                while (rawError < -MathF.PI) rawError += MathF.Tau;

                // Huygens-inspired rune-watch cadence coupling: master pulls follower gently toward phase lock
                float couplingGain = 0.028f * clarity01 * ((a.IsChiming || b.IsChiming) ? 2.4f : 1.0f);
                if (a.CadenceMode == QuicksilverClockCadenceMode.RuneSyncMaster &&
                    b.CadenceMode != QuicksilverClockCadenceMode.RuneSyncMaster)
                {
                    b.PendulumAngularVelRadS = Math.Clamp(b.PendulumAngularVelRadS - (rawError * couplingGain), -3.0f, 3.0f);
                    b.RuneSyncPhaseErrorRad = rawError;
                    b.RuneSyncClarity01 = MathF.Max(b.RuneSyncClarity01, clarity01);
                    a.RuneSyncClarity01 = MathF.Max(a.RuneSyncClarity01, clarity01);
                }
                else if (b.CadenceMode == QuicksilverClockCadenceMode.RuneSyncMaster &&
                         a.CadenceMode != QuicksilverClockCadenceMode.RuneSyncMaster)
                {
                    a.PendulumAngularVelRadS = Math.Clamp(a.PendulumAngularVelRadS + (rawError * couplingGain), -3.0f, 3.0f);
                    a.RuneSyncPhaseErrorRad = -rawError;
                    a.RuneSyncClarity01 = MathF.Max(a.RuneSyncClarity01, clarity01);
                    b.RuneSyncClarity01 = MathF.Max(b.RuneSyncClarity01, clarity01);
                }
                else
                {
                    float halfPull = rawError * couplingGain * 0.5f;
                    a.PendulumAngularVelRadS = Math.Clamp(a.PendulumAngularVelRadS + halfPull, -3.0f, 3.0f);
                    b.PendulumAngularVelRadS = Math.Clamp(b.PendulumAngularVelRadS - halfPull, -3.0f, 3.0f);
                    a.RuneSyncPhaseErrorRad = -rawError;
                    b.RuneSyncPhaseErrorRad = rawError;
                    a.RuneSyncClarity01 = MathF.Max(a.RuneSyncClarity01, clarity01);
                    b.RuneSyncClarity01 = MathF.Max(b.RuneSyncClarity01, clarity01);
                }

                a.CoupledSyncLinks++;
                b.CoupledSyncLinks++;

                if (_syncLinkCount < MaxSyncLinks)
                {
                    float chimeResDb = MathF.Max(a.BellSoundPressureLevelDb, b.BellSoundPressureLevelDb);
                    ref RuneWatchSyncLink link = ref _syncLinks[_syncLinkCount++];
                    link = new RuneWatchSyncLink
                    {
                        SourceClockId = a.ClockId,
                        TargetClockId = b.ClockId,
                        Origin = origin,
                        TerminalPoint = target,
                        SyncClarity01 = clarity01,
                        PhaseErrorRad = MathF.Abs(rawError),
                        SpanMeters = dist,
                        ChimeResonanceDb = chimeResDb > 0.0f ? chimeResDb * clarity01 : 48.0f * clarity01,
                        IsActive = 1,
                        IsRockOccluded = occluded,
                        Reserved = 0
                    };
                }
            }
        }

        // Pass 3: Classify operational states and aggregate lock-free DoubleBufferedSnapshot
        int activeCount = 0;
        int tickingCount = 0;
        int chimingCount = 0;
        int detunedCount = 0;
        float sumWind = 0.0f;
        float sumHgTempK = 0.0f;
        float sumAbsDrift = 0.0f;
        float peakBellDb = 0.0f;
        float totalBellPowerW = 0.0f;
        int totalVoxels = 0;

        for (int i = 0; i < clocks.Length; i++)
        {
            ref QuicksilverPendulumClockNode clock = ref clocks[i];
            if (clock.IsActive == 0) continue;

            if (clock.IsFloodedOrJammed != 0)
            {
                clock.OperationalState = QuicksilverClockOperationalState.FloodedOrJammed;
            }
            else if (clock.TorsionWind01 <= MinOperatingWind01)
            {
                clock.OperationalState = QuicksilverClockOperationalState.SpringExhausted;
            }
            else if (clock.CadenceMode == QuicksilverClockCadenceMode.Dormant)
            {
                clock.OperationalState = QuicksilverClockOperationalState.Stopped;
            }
            else if (clock.IsChiming)
            {
                clock.OperationalState = QuicksilverClockOperationalState.ChimingBell;
            }
            else if (clock.SeismicTremorIntensity01 >= 0.18f)
            {
                clock.OperationalState = QuicksilverClockOperationalState.SeismicDetuned;
            }
            else if (clock.CoupledSyncLinks > 0 && MathF.Abs(clock.RuneSyncPhaseErrorRad) < 0.35f)
            {
                clock.OperationalState = QuicksilverClockOperationalState.RuneSyncLocked;
            }
            else
            {
                clock.OperationalState = QuicksilverClockOperationalState.Ticking;
            }

            // Gentle decay on RuneSyncClarity01 when links disconnect
            if (clock.CoupledSyncLinks == 0)
            {
                clock.RuneSyncClarity01 = 0.0f;
                clock.RuneSyncPhaseErrorRad = 0.0f;
            }

            activeCount++;
            if (clock.IsTicking) tickingCount++;
            if (clock.IsChiming) chimingCount++;
            if (clock.OperationalState == QuicksilverClockOperationalState.SeismicDetuned) detunedCount++;

            sumWind += clock.TorsionWind01;
            sumHgTempK += clock.QuicksilverTempK;
            sumAbsDrift += MathF.Abs(clock.TimingDriftSecPerDay);
            if (clock.BellSoundPressureLevelDb > peakBellDb) peakBellDb = clock.BellSoundPressureLevelDb;
            totalBellPowerW += clock.BellAcousticPowerWatts;
            totalVoxels += clock.CoupledVoxelsCount;
        }

        _latestFrame = new QuicksilverPendulumClockSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveClockCount = activeCount,
            TickingClockCount = tickingCount,
            ChimingClockCount = chimingCount,
            SeismicDetunedCount = detunedCount,
            ActiveSyncLinkCount = _syncLinkCount,
            MeanTorsionWind01 = activeCount > 0 ? sumWind / activeCount : 0.0f,
            MeanQuicksilverTempK = activeCount > 0 ? sumHgTempK / activeCount : ReferenceCavernTempK,
            MeanAbsoluteDriftSecPerDay = activeCount > 0 ? sumAbsDrift / activeCount : 0.0f,
            PeakBellLevelDb = peakBellDb,
            TotalBellAcousticPowerWatts = totalBellPowerW,
            GlobalRuneWatchPhaseRad = globalRunePhaseRad,
            CoupledVoxelsStepped = totalVoxels
        };

        QuicksilverPendulumClockSnapshot targetSnapshot = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        targetSnapshot.CopyFrom(
            in _latestFrame,
            _clocks.AsSpan(0, _clockCount),
            _syncLinks.AsSpan(0, _syncLinkCount));
        _snapshotBuffer.Publish(targetSnapshot);
    }

    public void CaptureSnapshot(QuicksilverPendulumClockSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _clocks.AsSpan(0, _clockCount),
            _syncLinks.AsSpan(0, _syncLinkCount));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void TriggerImmediateBellStrike(ref QuicksilverPendulumClockNode clock, float intensity01)
    {
        clock.ChimeStrikePulse = 1;
        clock.TotalChimeCount++;
        clock.BellStrikeTimerSec = 2.60f;
        clock.BellVibrationAmplitude01 = Math.Clamp(MathF.Max(clock.BellVibrationAmplitude01 * 0.45f, intensity01), 0.15f, 1.0f);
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
