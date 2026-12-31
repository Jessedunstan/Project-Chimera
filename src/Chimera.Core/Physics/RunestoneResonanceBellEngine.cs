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

/// <summary>Role a cast-bronze rune bell plays in the cavern.</summary>
public enum RunestoneBellKind : byte
{
    GreatBeaconBell = 0,
    WardChime = 1,
    EchoWardChime = 2
}

/// <summary>Live acoustic / mechanical condition of a <see cref="RunestoneBellNode"/>.</summary>
public enum RunestoneBellState : byte
{
    Silent = 0,
    Swinging = 1,
    Tolling = 2,
    Resonating = 3,
    Muffled = 4,
    Shattered = 5
}

/// <summary>Discrete physical event emitted by <see cref="RunestoneResonanceBellEngine"/>.</summary>
public enum RunestoneBellEventKind : byte
{
    None = 0,
    StrikerToll = 1,
    WardChimePeal = 2,
    EchoReturn = 3,
    SympatheticRing = 4,
    HarmonicShatter = 5,
    HeroContactSwing = 6,
    BellTuned = 7,
    BrittleVoxelShatter = 8,
    RopePull = 9
}

/// <summary>
/// Unmanaged state of a cast-bronze rune bell hung from a basalt gantry with a pendulum striker.
/// Zero-GC contiguous iteration.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RunestoneBellNode
{
    public uint BellId;
    public Vector3 Position;
    public float FacingYawRad;

    // Cast bronze body
    public float BronzeMassKg;
    public float BellRadiusMeters;
    public float BellHeightMeters;
    public float WallThicknessMeters;
    public float FundamentalHz;
    public float QualityFactor;
    public float CastFlawStressConcentration;
    public float CrackLevel01;

    // Pendulum striker
    public float StrikerMassKg;
    public float PendulumLengthMeters;
    public float PendulumAngleRad;
    public float PendulumAngularVelRadPerSec;
    public float StrikeAngleRad;
    public float RopeDriveTorqueNm;

    // Ringing modal energy and acoustics
    public float RingEnergyJ;
    public float ShatterEnergyJ;
    public float DecayRatePerSec;
    public float AcousticPowerWatts;
    public float PressureAt1mPa;
    public float SplAt1mDb;
    public float ReverbRt60Sec;
    public float EchoDampingDb;
    public int EchoReturnsLastStrike;
    public uint TollCount;
    public ulong LastStrikeTick;

    // Ward-chime morale aura
    public float WardRadiusMeters;
    public float WardMorale01;

    public float PeakStressPa;
    public RunestoneBellKind Kind;
    public RunestoneBellState State;
    public byte IsActive;
    public byte IsAnchoredOnPlinth;
    public byte IsMuffled;
    public byte IsShattered;
    public byte StrikePulse;
    public byte Reserved0;
    public ushort Reserved1;

    /// <summary>True while ring energy is audible.</summary>
    public readonly bool IsRinging => IsActive != 0 && IsShattered == 0 && SplAt1mDb >= RunestoneResonanceBellEngine.AudibleSplDb;
}

/// <summary>An expanding spherical acoustic front (primary toll or cavern echo).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RunestoneBellWaveNode
{
    public uint SourceBellId;
    public Vector3 Origin;
    public float RadiusMeters;
    public float SpeedMps;
    public float AmplitudeAt1mPa;
    public float FrontPressurePa;
    public float FrequencyHz;
    public ulong SpawnTick;
    public byte Generation;
    public byte IsActive;
    public ushort Reserved;
}

/// <summary>Discrete interaction event.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RunestoneBellEvent
{
    public ulong MicroTickIndex;
    public uint BellId;
    public Vector3 WorldPosition;
    public float Magnitude;
    public float FrequencyHz;
    public RunestoneBellEventKind Kind;
    public byte Reserved0;
    public ushort Reserved1;
}

/// <summary>Aggregate per-tick telemetry.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RunestoneResonanceBellSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveBellCount;
    public int RingingBellCount;
    public int ShatteredBellCount;
    public int ActiveWaveCount;
    public int EventCount;
    public uint TotalTolls;
    public float PeakSplDb;
    public float TotalRingEnergyJ;
    public float PeakWardMorale01;
    public float PeakStressPa;
    public int BrittleVoxelsShattered;
}

/// <summary>Preallocated snapshot packet exchanged lock-free through <see cref="DoubleBufferedSnapshot{T}"/>.</summary>
public sealed class RunestoneResonanceBellSnapshot
{
    public bool Initialized;
    public RunestoneResonanceBellSnapshotFrame Frame;
    public readonly RunestoneBellNode[] Bells = new RunestoneBellNode[RunestoneResonanceBellEngine.MaxBells];
    public readonly RunestoneBellWaveNode[] Waves = new RunestoneBellWaveNode[RunestoneResonanceBellEngine.MaxWaves];
    public readonly RunestoneBellEvent[] Events = new RunestoneBellEvent[RunestoneResonanceBellEngine.MaxEvents];
    public int BellCount;
    public int WaveCount;
    public int EventCount;

    public void CopyFrom(
        in RunestoneResonanceBellSnapshotFrame frame,
        ReadOnlySpan<RunestoneBellNode> sourceBells,
        ReadOnlySpan<RunestoneBellWaveNode> sourceWaves,
        ReadOnlySpan<RunestoneBellEvent> sourceEvents)
    {
        Initialized = true;
        Frame = frame;
        int b = Math.Min(sourceBells.Length, Bells.Length);
        sourceBells.Slice(0, b).CopyTo(Bells);
        BellCount = b;
        int w = Math.Min(sourceWaves.Length, Waves.Length);
        sourceWaves.Slice(0, w).CopyTo(Waves);
        WaveCount = w;
        int e = Math.Min(sourceEvents.Length, Events.Length);
        sourceEvents.Slice(0, e).CopyTo(Events);
        EventCount = e;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Runestone Resonance Bell engine: cast-bronze rune bells, pendulum strikers,
/// spherical cavern acoustic wave propagation with voxel-traced echo returns and absorption, harmonic
/// shatter thresholds (stress-concentrated cast flaws), and ward-chime morale auras. Coupled to
/// <see cref="IVoxelVolume"/> (<see cref="VoxelWorld"/>), <see cref="VolumetricAcousticWaveEngine"/>,
/// and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class RunestoneResonanceBellEngine
{
    public const int MaxBells = 12;
    public const int MaxWaves = 96;
    public const int MaxEvents = 48;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float AudibleSplDb = 30.0f;
    public const float MoraleSplFloorDb = 40.0f;
    public const float MoraleSplSpanDb = 40.0f;
    public const float DefaultBronzeMassKg = 220.0f;
    public const float DefaultBellRadiusMeters = 0.42f;
    public const float DefaultBellHeightMeters = 0.70f;
    public const float DefaultStrikerMassKg = 14.0f;
    public const float DefaultPendulumLengthMeters = 0.85f;
    public const float DefaultStrikeAngleRad = 0.38f;
    public const float DefaultQualityFactor = 1800.0f;
    public const float DefaultCastFlawConcentration = 11.0f;
    public const float MinTuneHz = 80.0f;
    public const float MaxTuneHz = 1200.0f;
    public const float PlinthRadiusMeters = 0.95f;
    public const float PlinthHeightMeters = 0.50f;
    public const float BellHangBottomMeters = 0.95f;
    public const float MaxEchoRangeMeters = 22.0f;
    public const float MaxWaveRadiusMeters = 64.0f;
    public const float EchoRayStepMeters = 0.5f;
    public const float BrittleFractureRadiusMeters = 7.0f;

    // Bronze material constants (SI)
    private const float BronzeDensityKgM3 = 8800.0f;
    private const float BronzeYoungsModulusPa = 1.05e11f;
    private const float BronzeCastTensileStrengthPa = 2.1e8f;
    private const float AirDensityKgM3 = 1.204f;
    private const float GravityMps2 = 9.81f;
    private const float AirAbsorptionNeperPerMeter = 0.0045f;
    private const float StrikeTransferEfficiency = 0.55f;
    private const float StrikerRestitution = 0.45f;
    private const float PendulumDampingPerSec = 0.35f;
    private const float RockEchoReflection = 0.78f;
    private const float AcousticReferencePressurePa = 20.0e-6f;
    private const float AcousticGridImpulseGain = 3.5f;
    private const byte FluxSourcePillarId = 31;

    private static readonly Vector3[] EchoRayDirs =
    {
        new Vector3(1, 0, 0), new Vector3(-1, 0, 0),
        new Vector3(0, 1, 0), new Vector3(0, -1, 0),
        new Vector3(0, 0, 1), new Vector3(0, 0, -1)
    };

    private readonly RunestoneBellNode[] _bells = new RunestoneBellNode[MaxBells];
    private readonly RunestoneBellWaveNode[] _waves = new RunestoneBellWaveNode[MaxWaves];
    private readonly RunestoneBellEvent[] _events = new RunestoneBellEvent[MaxEvents];

    private int _bellCount;
    private int _waveCursor;
    private int _eventCount;
    private uint _nextBellId = 1u;
    private int _brittleShatteredThisTick;
    private RunestoneResonanceBellSnapshotFrame _latestFrame;

    private readonly RunestoneResonanceBellSnapshot _backBufferA = new();
    private readonly RunestoneResonanceBellSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<RunestoneResonanceBellSnapshot> _snapshotBuffer;
    private bool _useBufferA;

    private CausalFluxBus? _fluxBus;
    private VolumetricAcousticWaveEngine? _acoustics;
    private Vector3 _acousticGridCenterWorld;

    public RunestoneResonanceBellEngine()
    {
        _backBufferA.Initialized = true;
        _snapshotBuffer = new DoubleBufferedSnapshot<RunestoneResonanceBellSnapshot>(_backBufferA);
    }

    public int BellCount => _bellCount;
    public int EventCount => _eventCount;
    public ref readonly RunestoneResonanceBellSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<RunestoneBellNode> Bells => _bells.AsSpan(0, _bellCount);
    public ReadOnlySpan<RunestoneBellWaveNode> Waves => _waves;
    public ReadOnlySpan<RunestoneBellEvent> RecentEvents => _events.AsSpan(0, _eventCount);
    public DoubleBufferedSnapshot<RunestoneResonanceBellSnapshot> SnapshotBuffer => _snapshotBuffer;

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;

    /// <summary>Attach the volumetric acoustic grid; <paramref name="gridCenterWorld"/> is the world position of its center cell.</summary>
    public void AttachAcoustics(VolumetricAcousticWaveEngine? acoustics, Vector3 gridCenterWorld)
    {
        _acoustics = acoustics;
        if (IsFiniteVector(gridCenterWorld)) _acousticGridCenterWorld = gridCenterWorld;
    }

    public void Reset()
    {
        Array.Clear(_bells, 0, _bells.Length);
        Array.Clear(_waves, 0, _waves.Length);
        Array.Clear(_events, 0, _events.Length);
        _bellCount = 0;
        _waveCursor = 0;
        _eventCount = 0;
        _nextBellId = 1u;
        _latestFrame = default;
        _backBufferA.CopyFrom(in _latestFrame, ReadOnlySpan<RunestoneBellNode>.Empty, ReadOnlySpan<RunestoneBellWaveNode>.Empty, ReadOnlySpan<RunestoneBellEvent>.Empty);
        _backBufferB.CopyFrom(in _latestFrame, ReadOnlySpan<RunestoneBellNode>.Empty, ReadOnlySpan<RunestoneBellWaveNode>.Empty, ReadOnlySpan<RunestoneBellEvent>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    /// <summary>Hangs a new cast-bronze rune bell. Returns its id, or 0 when full / invalid.</summary>
    public uint RegisterBell(
        Vector3 position,
        float facingYawRad = 0.0f,
        RunestoneBellKind kind = RunestoneBellKind.GreatBeaconBell,
        float bronzeMassKg = DefaultBronzeMassKg,
        float bellRadiusMeters = DefaultBellRadiusMeters,
        float strikerMassKg = DefaultStrikerMassKg,
        float pendulumLengthMeters = DefaultPendulumLengthMeters,
        float castFlawConcentration = DefaultCastFlawConcentration)
    {
        if (_bellCount >= MaxBells || !IsFiniteVector(position) ||
            !float.IsFinite(facingYawRad) || !float.IsFinite(bronzeMassKg) ||
            !float.IsFinite(bellRadiusMeters) || !float.IsFinite(strikerMassKg) ||
            !float.IsFinite(pendulumLengthMeters) || !float.IsFinite(castFlawConcentration))
            return 0u;

        float mass = Math.Clamp(bronzeMassKg, 12.0f, 1500.0f);
        float radius = Math.Clamp(bellRadiusMeters, 0.15f, 1.2f);
        float height = Math.Clamp(radius * 1.65f, 0.25f, 1.9f);
        // Thin-shell thickness from mass: m = rho * (2 pi r h t) (open lateral shell approximation).
        float thickness = Math.Clamp(mass / (BronzeDensityKgM3 * MathF.Tau * radius * height), 0.008f, 0.12f);

        var b = new RunestoneBellNode
        {
            BellId = _nextBellId++,
            Position = position,
            FacingYawRad = facingYawRad,
            BronzeMassKg = mass,
            BellRadiusMeters = radius,
            BellHeightMeters = height,
            WallThicknessMeters = thickness,
            QualityFactor = DefaultQualityFactor,
            CastFlawStressConcentration = Math.Clamp(castFlawConcentration, 1.0f, 40.0f),
            StrikerMassKg = Math.Clamp(strikerMassKg, 1.0f, 120.0f),
            PendulumLengthMeters = Math.Clamp(pendulumLengthMeters, 0.3f, 2.5f),
            StrikeAngleRad = DefaultStrikeAngleRad,
            Kind = kind,
            State = RunestoneBellState.Silent,
            IsActive = 1,
            IsAnchoredOnPlinth = 1
        };
        RecomputeBellModal(ref b);
        _bells[_bellCount++] = b;
        return b.BellId;
    }

    /// <summary>Re-casts the wall thickness so the bell's fundamental matches <paramref name="targetHz"/>.</summary>
    public bool TuneBell(uint bellId, float targetHz)
    {
        int i = FindBellIndex(bellId);
        if (i < 0 || !float.IsFinite(targetHz)) return false;
        ref RunestoneBellNode b = ref _bells[i];
        float hz = Math.Clamp(targetHz, MinTuneHz, MaxTuneHz);
        float c = MathF.Sqrt(BronzeYoungsModulusPa / BronzeDensityKgM3);
        b.WallThicknessMeters = Math.Clamp(hz * b.BellRadiusMeters * b.BellRadiusMeters / (ModalK * c), 0.006f, 0.15f);
        // Re-cast conserves mass: radius is fixed, so mass follows thickness.
        b.BronzeMassKg = BronzeDensityKgM3 * MathF.Tau * b.BellRadiusMeters * b.BellHeightMeters * b.WallThicknessMeters;
        RecomputeBellModal(ref b);
        b.RingEnergyJ = 0.0f;
        b.CrackLevel01 = 0.0f;
        b.IsShattered = 0;
        b.State = RunestoneBellState.Silent;
        EmitEvent(0UL, b.BellId, b.Position, hz, b.FundamentalHz, RunestoneBellEventKind.BellTuned);
        return true;
    }

    public bool SetKind(uint bellId, RunestoneBellKind kind)
    {
        int i = FindBellIndex(bellId);
        if (i < 0) return false;
        _bells[i].Kind = kind;
        return true;
    }

    public bool SetMuffled(uint bellId, bool muffled)
    {
        int i = FindBellIndex(bellId);
        if (i < 0) return false;
        _bells[i].IsMuffled = muffled ? (byte)1 : (byte)0;
        return true;
    }

    /// <summary>Applies a rope pull: angular impulse on the pendulum striker (N·m·s).</summary>
    public bool PullRope(uint bellId, float angularImpulse)
    {
        int i = FindBellIndex(bellId);
        if (i < 0 || !float.IsFinite(angularImpulse)) return false;
        ref RunestoneBellNode b = ref _bells[i];
        if (b.IsActive == 0 || b.IsShattered != 0) return false;
        float inertia = b.StrikerMassKg * b.PendulumLengthMeters * b.PendulumLengthMeters;
        b.PendulumAngularVelRadPerSec = Math.Clamp(b.PendulumAngularVelRadPerSec + (angularImpulse / inertia), -14.0f, 14.0f);
        EmitEvent(0UL, b.BellId, b.Position, angularImpulse, b.FundamentalHz, RunestoneBellEventKind.RopePull);
        return true;
    }

    /// <summary>Sets a sustained rope-drive torque (resonant pumping) on the pendulum.</summary>
    public bool SetRopeDrive(uint bellId, float torqueNm)
    {
        int i = FindBellIndex(bellId);
        if (i < 0 || !float.IsFinite(torqueNm)) return false;
        _bells[i].RopeDriveTorqueNm = Math.Clamp(torqueNm, -400.0f, 400.0f);
        return true;
    }

    /// <summary>Recasts a shattered or cracked bell (repair).</summary>
    public bool RecastBell(uint bellId)
    {
        int i = FindBellIndex(bellId);
        if (i < 0) return false;
        ref RunestoneBellNode b = ref _bells[i];
        b.CrackLevel01 = 0.0f;
        b.IsShattered = 0;
        b.RingEnergyJ = 0.0f;
        b.PendulumAngleRad = 0.0f;
        b.PendulumAngularVelRadPerSec = 0.0f;
        b.State = RunestoneBellState.Silent;
        RecomputeBellModal(ref b);
        return true;
    }

    /// <summary>Morale aura 0..1 at a world position from all ringing wards, with spherical spreading and air absorption.</summary>
    public float SampleMoraleAura(Vector3 worldPos)
    {
        float best = 0.0f;
        for (int i = 0; i < _bellCount; i++)
        {
            ref readonly RunestoneBellNode b = ref _bells[i];
            if (b.IsActive == 0 || b.IsShattered != 0 || b.WardMorale01 <= 0.0f) continue;
            float d = Vector3.Distance(worldPos, b.Position);
            if (d > b.WardRadiusMeters) continue;
            float spl = b.SplAt1mDb - (20.0f * MathF.Log10(MathF.Max(d, 1.0f))) - (AirAbsorptionNeperPerMeter * 8.686f * d);
            float m = Math.Clamp((spl - MoraleSplFloorDb) / MoraleSplSpanDb, 0.0f, 1.0f) * b.WardMorale01;
            if (m > best) best = m;
        }
        return best;
    }

    /// <summary>Resolves Hero collision against the plinth and the hanging bell body; contact swings the striker.</summary>
    public bool ResolveHeroCollision(
        ref Vector3 heroPosition,
        ref Vector3 heroVelocity,
        ref bool isGrounded,
        float heroRadius = 0.35f,
        float heroHeight = 1.75f,
        ulong microTickIndex = 0UL)
    {
        bool touched = false;
        float hr = Math.Clamp(heroRadius, 0.15f, 1.2f);
        float hh = Math.Clamp(heroHeight, 0.8f, 3.0f);

        for (int i = 0; i < _bellCount; i++)
        {
            ref RunestoneBellNode b = ref _bells[i];
            if (b.IsActive == 0) continue;

            float dx = heroPosition.X - b.Position.X;
            float dz = heroPosition.Z - b.Position.Z;
            float dist = MathF.Sqrt((dx * dx) + (dz * dz));
            float nx = dist > 1e-4f ? dx / dist : 1.0f;
            float nz = dist > 1e-4f ? dz / dist : 0.0f;
            float feet = heroPosition.Y;
            float plinthTop = b.Position.Y + PlinthHeightMeters;

            // Plinth cylinder (step-up allowed)
            if (dist < PlinthRadiusMeters + hr && feet < plinthTop && feet + hh > b.Position.Y)
            {
                if (feet >= plinthTop - 0.30f)
                {
                    heroPosition.Y = plinthTop;
                    if (heroVelocity.Y < 0.0f) heroVelocity.Y = 0.0f;
                    isGrounded = true;
                }
                else
                {
                    float push = (PlinthRadiusMeters + hr) - dist;
                    heroPosition.X += nx * push;
                    heroPosition.Z += nz * push;
                    float vin = (heroVelocity.X * -nx) + (heroVelocity.Z * -nz);
                    if (vin > 0.0f)
                    {
                        heroVelocity.X += nx * vin;
                        heroVelocity.Z += nz * vin;
                    }
                }
                touched = true;
                continue;
            }

            // Hanging bell body cylinder
            float bodyBottom = b.Position.Y + BellHangBottomMeters;
            float bodyTop = bodyBottom + b.BellHeightMeters;
            if (b.IsShattered == 0 && dist < b.BellRadiusMeters + hr && feet < bodyTop && feet + hh > bodyBottom)
            {
                float push = (b.BellRadiusMeters + hr) - dist;
                heroPosition.X += nx * push;
                heroPosition.Z += nz * push;
                float vin = (heroVelocity.X * -nx) + (heroVelocity.Z * -nz);
                if (vin > 0.0f)
                {
                    heroVelocity.X += nx * vin;
                    heroVelocity.Z += nz * vin;
                    float inertia = b.StrikerMassKg * b.PendulumLengthMeters * b.PendulumLengthMeters;
                    b.PendulumAngularVelRadPerSec = Math.Clamp(
                        b.PendulumAngularVelRadPerSec + (vin * b.BronzeMassKg * 0.02f / inertia), -14.0f, 14.0f);
                    if ((microTickIndex % 15UL) == 0UL)
                    {
                        EmitEvent(microTickIndex, b.BellId, heroPosition, vin, b.FundamentalHz, RunestoneBellEventKind.HeroContactSwing);
                    }
                }
                touched = true;
            }
        }

        return touched;
    }

    /// <summary>Advance all bells, waves and ward auras by one 60 Hz tick.</summary>
    public void Step(ulong microTickIndex, IVoxelVolume? voxelVolume = null, CausalFluxBus? fluxBus = null)
    {
        CausalFluxBus? bus = fluxBus ?? _fluxBus;
        _eventCount = 0;
        _brittleShatteredThisTick = 0;
        float dt = FixedDeltaTime;
        float peakSpl = 0.0f, totalEnergy = 0.0f, peakMorale = 0.0f, peakStress = 0.0f;
        int active = 0, ringing = 0, shattered = 0;
        uint totalTolls = 0u;

        for (int i = 0; i < _bellCount; i++)
        {
            ref RunestoneBellNode b = ref _bells[i];
            if (b.IsActive == 0) continue;
            active++;
            b.StrikePulse = 0;

            if (b.IsShattered != 0)
            {
                b.State = RunestoneBellState.Shattered;
                b.RingEnergyJ = 0.0f;
                b.PressureAt1mPa = 0.0f;
                b.SplAt1mDb = 0.0f;
                b.WardMorale01 = 0.0f;
                b.WardRadiusMeters = 0.0f;
                shattered++;
                continue;
            }

            // Anchored check: solid plinth voxel directly below.
            if (voxelVolume != null)
            {
                int bx = (int)MathF.Floor(b.Position.X);
                int by = (int)MathF.Floor(b.Position.Y) - 1;
                int bz = (int)MathF.Floor(b.Position.Z);
                b.IsAnchoredOnPlinth = voxelVolume.GetVoxel(bx, by, bz).IsSolid ? (byte)1 : (byte)0;
            }

            StepPendulumAndStrike(ref b, microTickIndex, voxelVolume, bus, dt);
            StepRingAndFatigue(ref b, microTickIndex, voxelVolume, bus, dt);

            if (b.IsShattered == 0)
            {
                StepWardAura(ref b, microTickIndex, bus);
            }

            if (b.SplAt1mDb > peakSpl) peakSpl = b.SplAt1mDb;
            if (b.WardMorale01 > peakMorale) peakMorale = b.WardMorale01;
            if (b.PeakStressPa > peakStress) peakStress = b.PeakStressPa;
            totalEnergy += b.RingEnergyJ;
            totalTolls += b.TollCount;
            if (b.IsRinging) ringing++;
            if (b.IsShattered != 0) shattered++;
        }

        if ((microTickIndex % 4UL) == 0UL) StepSympatheticCoupling(microTickIndex, dt * 4.0f);
        int activeWaves = StepWaves(microTickIndex, dt, bus);

        _latestFrame = new RunestoneResonanceBellSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveBellCount = active,
            RingingBellCount = ringing,
            ShatteredBellCount = shattered,
            ActiveWaveCount = activeWaves,
            EventCount = _eventCount,
            TotalTolls = totalTolls,
            PeakSplDb = peakSpl,
            TotalRingEnergyJ = totalEnergy,
            PeakWardMorale01 = peakMorale,
            PeakStressPa = peakStress,
            BrittleVoxelsShattered = _brittleShatteredThisTick
        };

        RunestoneResonanceBellSnapshot target = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        target.CopyFrom(in _latestFrame, _bells.AsSpan(0, _bellCount), _waves, _events.AsSpan(0, _eventCount));
        _snapshotBuffer.Publish(target);
    }

    // ------------------------------------------------------------------ internals

    private const float ModalK = 0.24f;

    private static void RecomputeBellModal(ref RunestoneBellNode b)
    {
        float c = MathF.Sqrt(BronzeYoungsModulusPa / BronzeDensityKgM3);
        b.FundamentalHz = Math.Clamp(ModalK * c * b.WallThicknessMeters / (b.BellRadiusMeters * b.BellRadiusMeters), 20.0f, 4000.0f);

        // Strain-energy capacity of the cast shell, reduced by rune-engraving stress concentration (Kt^2).
        float volume = b.BronzeMassKg / BronzeDensityKgM3;
        float capacity = (BronzeCastTensileStrengthPa * BronzeCastTensileStrengthPa / (2.0f * BronzeYoungsModulusPa)) * volume;
        float kt = MathF.Max(1.0f, b.CastFlawStressConcentration);
        b.ShatterEnergyJ = capacity / (kt * kt);
    }

    private void StepPendulumAndStrike(
        ref RunestoneBellNode b, ulong tick, IVoxelVolume? vox, CausalFluxBus? bus, float dt)
    {
        float inertia = b.StrikerMassKg * b.PendulumLengthMeters * b.PendulumLengthMeters;
        float drive = b.RopeDriveTorqueNm;

        if (bus != null)
        {
            float ks = bus.Sample(b.Position, CausalFluxKind.KineticShockwave, tick);
            float ss = bus.Sample(b.Position, CausalFluxKind.SeismicStrain, tick);
            drive += (ks + ss) * 0.8f * (b.PendulumAngleRad >= 0.0f ? 1.0f : -1.0f);
        }

        float theta = b.PendulumAngleRad;
        float omega = b.PendulumAngularVelRadPerSec;
        float alpha = (-GravityMps2 / b.PendulumLengthMeters * MathF.Sin(theta))
                      - (PendulumDampingPerSec * omega)
                      + (drive / inertia);
        omega += alpha * dt;
        theta += omega * dt;

        if (MathF.Abs(theta) >= b.StrikeAngleRad && (theta * omega) > 0.0f)
        {
            float vTip = MathF.Abs(omega) * b.PendulumLengthMeters;
            float strikerEnergy = 0.5f * b.StrikerMassKg * vTip * vTip;
            float gain = strikerEnergy * StrikeTransferEfficiency * (b.IsMuffled != 0 ? 0.25f : 1.0f);
            theta = MathF.Sign(theta) * b.StrikeAngleRad;
            omega = -omega * StrikerRestitution;

            if (gain > 0.02f)
            {
                b.RingEnergyJ += gain;
                b.TollCount++;
                b.LastStrikeTick = tick;
                b.StrikePulse = 1;
                OnStrike(ref b, tick, vox, bus, gain);
            }
        }

        b.PendulumAngleRad = float.IsFinite(theta) ? Math.Clamp(theta, -1.4f, 1.4f) : 0.0f;
        b.PendulumAngularVelRadPerSec = float.IsFinite(omega) ? Math.Clamp(omega, -14.0f, 14.0f) : 0.0f;
    }

    private void OnStrike(ref RunestoneBellNode b, ulong tick, IVoxelVolume? vox, CausalFluxBus? bus, float gainJ)
    {
        float p1m = EstimateStrikePressure(in b, gainJ);
        float c = SpeedOfSound(290.15f);
        Vector3 origin = b.Position + new Vector3(0.0f, BellHangBottomMeters + (b.BellHeightMeters * 0.5f), 0.0f);
        float hz = b.FundamentalHz;

        SpawnWave(b.BellId, origin, c, p1m, hz, tick, 0);
        EmitEvent(tick, b.BellId, origin, gainJ,hz,
            b.Kind == RunestoneBellKind.WardChime || b.Kind == RunestoneBellKind.EchoWardChime
                ? RunestoneBellEventKind.WardChimePeal
                : RunestoneBellEventKind.StrikerToll);

        // Acoustic grid coupling.
        if (_acoustics != null)
        {
            int gx = (int)MathF.Floor(origin.X - _acousticGridCenterWorld.X) + (_acoustics.DimX / 2);
            int gy = (int)MathF.Floor(origin.Y - _acousticGridCenterWorld.Y) + (_acoustics.DimY / 2);
            int gz = (int)MathF.Floor(origin.Z - _acousticGridCenterWorld.Z) + (_acoustics.DimZ / 2);
            if (gx >= 0 && gx < _acoustics.DimX && gy >= 0 && gy < _acoustics.DimY && gz >= 0 && gz < _acoustics.DimZ)
            {
                _acoustics.InjectImpulse(gx, gy, gz, Math.Clamp(p1m * AcousticGridImpulseGain * 0.1f, 0.05f, 12.0f));
            }
        }

        // Voxel-traced echo returns (cavern geometry).
        b.EchoReturnsLastStrike = 0;
        float absorbedDb = 0.0f;
        float meanHitDist = 0.0f;
        if (vox != null)
        {
            for (int d = 0; d < EchoRayDirs.Length; d++)
            {
                Vector3 dir = EchoRayDirs[d];
                float hit = -1.0f;
                for (float t = EchoRayStepMeters; t <= MaxEchoRangeMeters; t += EchoRayStepMeters)
                {
                    Vector3 s = origin + (dir * t);
                    if (vox.GetVoxel((int)MathF.Floor(s.X), (int)MathF.Floor(s.Y), (int)MathF.Floor(s.Z)).IsSolid)
                    {
                        hit = t;
                        break;
                    }
                }

                if (hit < 0.0f) continue;
                float pathAtten = MathF.Exp(-AirAbsorptionNeperPerMeter * 2.0f * hit);
                float echoAmp = p1m * RockEchoReflection * pathAtten / MathF.Max(hit, 1.0f);
                absorbedDb += -20.0f * MathF.Log10(MathF.Max(RockEchoReflection * pathAtten, 1e-4f));
                meanHitDist += hit;
                b.EchoReturnsLastStrike++;
                Vector3 hitPoint = origin + (dir * (hit - EchoRayStepMeters));
                ulong delayTicks = (ulong)MathF.Ceiling(hit / c / FixedDeltaTime);
                SpawnWave(b.BellId, hitPoint, c, echoAmp * MathF.Max(hit, 1.0f), hz, tick + delayTicks, 1);
            }
        }

        if (b.EchoReturnsLastStrike > 0)
        {
            b.EchoDampingDb = absorbedDb / b.EchoReturnsLastStrike;
            meanHitDist /= b.EchoReturnsLastStrike;
            // Sabine-style RT60 for an enclosure of mean free path ~ meanHitDist.
            float absorptionCoeff = 1.0f - RockEchoReflection;
            b.ReverbRt60Sec = Math.Clamp(0.161f * (4.0f * meanHitDist / 6.0f) / (absorptionCoeff * 6.0f), 0.1f, 12.0f);
        }
        else
        {
            b.EchoDampingDb = 0.0f;
            b.ReverbRt60Sec = 0.0f;
        }

        bus?.Emit(CausalFluxQuantum.Create(
            origin,
            Math.Clamp(MathF.Sqrt(gainJ) * 0.25f, 0.1f, 9.0f),
            Math.Clamp(8.0f + (p1m * 0.05f), 8.0f, 40.0f),
            tick,
            CausalFluxKind.KineticShockwave,
            FluxSourcePillarId));
    }

    private void StepRingAndFatigue(
        ref RunestoneBellNode b, ulong tick, IVoxelVolume? vox, CausalFluxBus? bus, float dt)
    {
        float q = b.QualityFactor * (1.0f - (0.85f * b.CrackLevel01)) * (b.IsMuffled != 0 ? 0.05f : 1.0f);
        b.DecayRatePerSec = MathF.PI * b.FundamentalHz / MathF.Max(q, 1.0f);
        b.RingEnergyJ *= MathF.Exp(-2.0f * b.DecayRatePerSec * dt);
        if (b.RingEnergyJ < 1e-5f) b.RingEnergyJ = 0.0f;

        b.AcousticPowerWatts = b.RingEnergyJ * 2.0f * b.DecayRatePerSec;
        float p = MathF.Sqrt(MathF.Max(b.AcousticPowerWatts, 0.0f) * AirDensityKgM3 * SpeedOfSound(290.15f) / (4.0f * MathF.PI));
        b.PressureAt1mPa = p;
        b.SplAt1mDb = p > AcousticReferencePressurePa ? 20.0f * MathF.Log10(p / AcousticReferencePressurePa) : 0.0f;

        // Peak flexural stress: strain energy density u = E/V -> sigma = Kt * sqrt(2 * Ebronze * u)
        float volume = b.BronzeMassKg / BronzeDensityKgM3;
        float u = b.RingEnergyJ / MathF.Max(volume, 1e-4f);
        b.PeakStressPa = b.CastFlawStressConcentration * MathF.Sqrt(2.0f * BronzeYoungsModulusPa * u);

        // Harmonic shatter threshold: fatigue crack grows once stress passes the cast tensile strength.
        if (b.PeakStressPa > BronzeCastTensileStrengthPa)
        {
            b.CrackLevel01 += ((b.PeakStressPa / BronzeCastTensileStrengthPa) - 1.0f + 0.05f) * dt * 2.5f;
        }

        if (b.RingEnergyJ >= b.ShatterEnergyJ * 4.0f) b.CrackLevel01 = 1.0f;

        if (b.CrackLevel01 >= 1.0f)
        {
            ShatterBell(ref b, tick, vox, bus);
            return;
        }

        if (b.IsMuffled != 0 && b.RingEnergyJ > 0.0f) b.State = RunestoneBellState.Muffled;
        else if (b.SplAt1mDb >= 90.0f) b.State = RunestoneBellState.Resonating;
        else if (b.IsRinging) b.State = RunestoneBellState.Tolling;
        else if (MathF.Abs(b.PendulumAngleRad) > 0.02f || MathF.Abs(b.PendulumAngularVelRadPerSec) > 0.05f) b.State = RunestoneBellState.Swinging;
        else b.State = RunestoneBellState.Silent;
    }

    private void ShatterBell(ref RunestoneBellNode b, ulong tick, IVoxelVolume? vox, CausalFluxBus? bus)
    {
        float released = MathF.Max(b.RingEnergyJ, b.ShatterEnergyJ);
        Vector3 origin = b.Position + new Vector3(0.0f, BellHangBottomMeters + (b.BellHeightMeters * 0.5f), 0.0f);
        // Impulsive burst: all stored modal energy radiated over ~5 ms.
        float burstPower = released / 0.005f;
        float pBurst = MathF.Sqrt(burstPower * AirDensityKgM3 * SpeedOfSound(290.15f) / (4.0f * MathF.PI));

        b.IsShattered = 1;
        b.State = RunestoneBellState.Shattered;
        b.RingEnergyJ = 0.0f;
        b.CrackLevel01 = 1.0f;
        SpawnWave(b.BellId, origin, SpeedOfSound(290.15f), pBurst, b.FundamentalHz * 2.0f, tick, 0);
        EmitEvent(tick, b.BellId, origin, released, b.FundamentalHz, RunestoneBellEventKind.HarmonicShatter);

        bus?.Emit(CausalFluxQuantum.Create(
            origin,
            Math.Clamp(MathF.Sqrt(released) * 0.3f, 1.0f, 9.5f),
            24.0f,
            tick,
            CausalFluxKind.KineticShockwave,
            FluxSourcePillarId));

        if (vox != null)
        {
            ShatterBrittleVoxels(vox, origin, BrittleFractureRadiusMeters, pBurst, tick, b.BellId);
        }
    }

    /// <summary>Obsidian and quartzite crystal voxels fracture when sound pressure at their range exceeds their toughness.</summary>
    private void ShatterBrittleVoxels(IVoxelVolume vox, Vector3 origin, float radius, float pBurstPa, ulong tick, uint bellId)
    {
        int r = (int)MathF.Ceiling(radius);
        int ox = (int)MathF.Floor(origin.X), oy = (int)MathF.Floor(origin.Y), oz = (int)MathF.Floor(origin.Z);
        int broken = 0;
        for (int dx = -r; dx <= r; dx++)
        for (int dy = -r; dy <= r; dy++)
        for (int dz = -r; dz <= r; dz++)
        {
            float d = MathF.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            if (d > radius) continue;
            Voxel v = vox.GetVoxel(ox + dx, oy + dy, oz + dz);
            if (v.Material != MaterialId.RockObsidian && v.Material != MaterialId.RockQuartzite) continue;
            float pLocal = pBurstPa * MathF.Exp(-AirAbsorptionNeperPerMeter * d) / MathF.Max(d, 1.0f);
            float tensileFractureKpa = MaterialRegistry.GetProperties(v.Material).TensileFracture;
            float toughnessPa = tensileFractureKpa > 0.0f ? Math.Clamp(tensileFractureKpa * 0.00025f, 40.0f, 300.0f) : 120.0f;
            if (pLocal >= toughnessPa && vox.SetVoxel(ox + dx, oy + dy, oz + dz, default(Voxel)))
            {
                broken++;
            }
        }

        if (broken > 0)
        {
            _brittleShatteredThisTick += broken;
            EmitEvent(tick, bellId, origin, broken, 0.0f, RunestoneBellEventKind.BrittleVoxelShatter);
        }
    }

    private void StepWardAura(ref RunestoneBellNode b, ulong tick, CausalFluxBus? bus)
    {
        float kindFactor = b.Kind switch
        {
            RunestoneBellKind.WardChime => 1.0f,
            RunestoneBellKind.EchoWardChime => 0.85f,
            _ => 0.30f
        };
        float spl = b.SplAt1mDb;
        b.WardMorale01 = Math.Clamp((spl - MoraleSplFloorDb) / MoraleSplSpanDb, 0.0f, 1.0f) * kindFactor;
        // Radius where free-field SPL falls to the audible floor (spreading + air absorption, solved iteratively once per tick).
        float radius = 0.0f;
        if (spl > MoraleSplFloorDb)
        {
            radius = MathF.Pow(10.0f, (spl - MoraleSplFloorDb) / 20.0f);
            radius = radius / (1.0f + (AirAbsorptionNeperPerMeter * 8.686f * radius / 20.0f));
        }
        b.WardRadiusMeters = Math.Clamp(radius, 0.0f, 48.0f);

        if (bus != null && b.WardMorale01 > 0.05f && (tick % 20UL) == 0UL)
        {
            bus.Emit(CausalFluxQuantum.Create(
                b.Position + new Vector3(0.0f, BellHangBottomMeters, 0.0f),
                Math.Clamp(b.WardMorale01 * 4.0f, 0.1f, 6.0f),
                Math.Max(b.WardRadiusMeters, 4.0f),
                tick,
                CausalFluxKind.BioElectricSomatic,
                FluxSourcePillarId));
        }
    }

    /// <summary>Bells with near-matching fundamentals ring each other when an acoustic front crosses them.</summary>
    private void StepSympatheticCoupling(ulong tick, float dt)
    {
        for (int w = 0; w < MaxWaves; w++)
        {
            ref RunestoneBellWaveNode wave = ref _waves[w];
            if (wave.IsActive == 0 || wave.RadiusMeters <= 0.0f || wave.FrontPressurePa < 0.05f) continue;

            for (int i = 0; i < _bellCount; i++)
            {
                ref RunestoneBellNode b = ref _bells[i];
                if (b.IsActive == 0 || b.IsShattered != 0 || b.BellId == wave.SourceBellId) continue;
                Vector3 centre = b.Position + new Vector3(0.0f, BellHangBottomMeters + (b.BellHeightMeters * 0.5f), 0.0f);
                float d = Vector3.Distance(centre, wave.Origin);
                if (MathF.Abs(d - wave.RadiusMeters) > (wave.SpeedMps * dt * 0.5f) + 0.3f) continue;

                float bandwidth = b.FundamentalHz / 40.0f;
                float df = wave.FrequencyHz - b.FundamentalHz;
                float lorentz = 1.0f / (1.0f + ((df * df) / (bandwidth * bandwidth)));
                float intensity = (wave.FrontPressurePa * wave.FrontPressurePa) / (AirDensityKgM3 * wave.SpeedMps);
                float area = MathF.PI * b.BellRadiusMeters * b.BellRadiusMeters;
                float gain = intensity * area * lorentz * 0.25f;
                if (gain > 1e-4f)
                {
                    b.RingEnergyJ += gain;
                    if (lorentz > 0.5f)
                    {
                        EmitEvent(tick, b.BellId, centre, gain, b.FundamentalHz, RunestoneBellEventKind.SympatheticRing);
                    }
                }
            }
        }
    }

    private int StepWaves(ulong tick, float dt, CausalFluxBus? bus)
    {
        int count = 0;
        for (int w = 0; w < MaxWaves; w++)
        {
            ref RunestoneBellWaveNode wave = ref _waves[w];
            if (wave.IsActive == 0) continue;

            if (tick < wave.SpawnTick)
            {
                wave.RadiusMeters = 0.0f;
                wave.FrontPressurePa = 0.0f;
                count++;
                continue;
            }

            if (wave.RadiusMeters == 0.0f && wave.Generation > 0 && tick >= wave.SpawnTick)
            {
                EmitEvent(tick, wave.SourceBellId, wave.Origin, wave.AmplitudeAt1mPa, wave.FrequencyHz, RunestoneBellEventKind.EchoReturn);
            }

            float radius = wave.SpeedMps * (tick - wave.SpawnTick + 1UL) * dt;
            wave.RadiusMeters = radius;
            float r = MathF.Max(radius, 1.0f);
            wave.FrontPressurePa = wave.AmplitudeAt1mPa * MathF.Exp(-AirAbsorptionNeperPerMeter * radius) / r;

            if (radius > MaxWaveRadiusMeters || wave.FrontPressurePa < 0.01f)
            {
                wave.IsActive = 0;
                continue;
            }
            count++;
        }
        return count;
    }

    private void SpawnWave(uint bellId, Vector3 origin, float speed, float ampAt1m, float hz, ulong spawnTick, byte generation)
    {
        if (!float.IsFinite(ampAt1m) || ampAt1m <= 0.0f) return;
        int idx = _waveCursor;
        // Prefer a free slot; fall back to overwrite oldest (ring cursor).
        for (int k = 0; k < MaxWaves; k++)
        {
            int c = (_waveCursor + k) % MaxWaves;
            if (_waves[c].IsActive == 0) { idx = c; break; }
        }
        _waveCursor = (idx + 1) % MaxWaves;
        _waves[idx] = new RunestoneBellWaveNode
        {
            SourceBellId = bellId,
            Origin = origin,
            RadiusMeters = 0.0f,
            SpeedMps = speed,
            AmplitudeAt1mPa = ampAt1m,
            FrontPressurePa = ampAt1m,
            FrequencyHz = hz,
            SpawnTick = spawnTick,
            Generation = generation,
            IsActive = 1
        };
    }

    private static float EstimateStrikePressure(in RunestoneBellNode b, float gainJ)
    {
        // Peak 1 m pressure of the initial toll: power = E * 2 * decay, same free-field relation used while ringing.
        float decay = MathF.PI * b.FundamentalHz / MathF.Max(b.QualityFactor, 1.0f);
        float power = gainJ * 2.0f * decay;
        return MathF.Sqrt(power * AirDensityKgM3 * SpeedOfSound(290.15f) / (4.0f * MathF.PI));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SpeedOfSound(float tempK) => 331.3f * MathF.Sqrt(MathF.Max(tempK, 100.0f) / 273.15f);

    private int FindBellIndex(uint bellId)
    {
        for (int i = 0; i < _bellCount; i++)
        {
            if (_bells[i].IsActive != 0 && _bells[i].BellId == bellId) return i;
        }
        return -1;
    }

    private void EmitEvent(ulong tick, uint bellId, Vector3 pos, float magnitude, float hz, RunestoneBellEventKind kind)
    {
        if (_eventCount >= MaxEvents) return;
        _events[_eventCount++] = new RunestoneBellEvent
        {
            MicroTickIndex = tick,
            BellId = bellId,
            WorldPosition = pos,
            Magnitude = magnitude,
            FrequencyHz = hz,
            Kind = kind
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
