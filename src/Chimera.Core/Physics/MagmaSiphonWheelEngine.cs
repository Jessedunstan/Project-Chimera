using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Siphon weir discipline governing a dwarven magma siphon paddlewheel and obsidian slag flume.
/// </summary>
public enum MagmaSiphonDiscipline : byte
{
    NaturalSiphon = 0,
    RunestoneWeir = 1,
    HighHeadOverdrive = 2,
    AutoSlagPulse = 3,
    ValveClosed = 4
}

/// <summary>
/// Live hydraulic, thermal, and mechanical state of a <see cref="MagmaSiphonWheelNode"/>.
/// </summary>
public enum MagmaSiphonWheelMode : byte
{
    SealedIdle = 0,
    SiphonFlowing = 1,
    HeatExchanging = 2,
    SlagShedding = 3,
    OverdriveWeir = 4,
    FloodQuenched = 5,
    BrakeLocked = 6
}

/// <summary>
/// Obsidian slag-crust accretion and shedding cycle on the stone paddlewheel blades.
/// </summary>
public enum ObsidianSlagState : byte
{
    CleanPaddles = 0,
    Glazing = 1,
    Encrusted = 2,
    Shedding = 3,
    FlumeClearing = 4
}

/// <summary>
/// Discrete physical event emitted by <see cref="MagmaSiphonWheelEngine"/>.
/// </summary>
public enum MagmaSiphonWheelEventKind : byte
{
    None = 0,
    SiphonPrimed = 1,
    SlagCrustShed = 2,
    HeatPlumeBurst = 3,
    PaddleWheelStalled = 4,
    WeirAdjusted = 5,
    WaterQuenchExplosion = 6,
    HeroContactTorque = 7
}

/// <summary>
/// Unmanaged 4-byte-packed state for a basalt-lined magma siphon channel, stone paddlewheel,
/// basalt heat exchanger, and angled obsidian slag-crust shedding flume (0B steady-state GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagmaSiphonWheelNode
{
    public uint WheelId;
    public Vector3 Position;
    public float FacingYawRad;

    // Geometry
    public float SiphonHeadHeightMeters;
    public float ChannelLengthMeters;
    public float ChannelWidthMeters;
    public float PaddleWheelRadiusMeters;

    // M1 & M2: Magma Siphon Convection Head & Channel Hydraulics
    public float ReservoirMagmaTempK;
    public float ExhaustMagmaTempK;
    public float AmbientCavernTempK;
    public float MagmaDensityKgM3;
    public float MagmaViscosityPaS;
    public float SiphonValveAperture01;
    public float ConvectionHeadPressureKPa;
    public float MagmaMassFlowKgPerSec;
    public float SiphonJetVelocityMps;
    public float FlumeLevel01;

    // M1: Stone Paddlewheel & Shaft Torque
    public float WheelMassKg;
    public float WheelInertiaKgM2;
    public float WheelAngleRad;
    public float AngularVelocityRadPerSec;
    public float TargetMaxAngularVelRadPerSec;
    public float HydrodynamicTorqueNm;
    public float ViscousDragTorqueNm;
    public float BearingFrictionTorqueNm;
    public float BrakeTorqueNm;
    public float NetShaftTorqueNm;
    public float ShaftPowerWatts;
    public float FlywheelKineticEnergyJ;

    // M1: Obsidian Slag-Crust Accretion & Shedding Flumes
    public float SlagCrustThicknessMm;
    public float SlagCrustMassKg;
    public float SlagShedRateKgPerSec;
    public float TotalObsidianSlagShedKg;
    public uint SlagShardCountShed;
    public float FlumeSlopeRad;
    public float FlumeDischargeVelocityMps;
    public float SlagChiselPulse01;

    // M2: Basalt Heat-Exchanger Plume & World Coupling
    public float HeatExchangerEfficiency01;
    public float HeatExchangedWatts;
    public float PlumeDraftVelocityMps;
    public float ExchangerWallTempK;
    public float AcousticHumSplDb;
    public float AcousticPowerWatts;
    public int CoupledVoxelsCount;

    public MagmaSiphonDiscipline Discipline;
    public MagmaSiphonWheelMode OperationalState;
    public ObsidianSlagState SlagState;
    public byte IsActive;
    public byte IsAnchoredInBasalt;
    public byte HasMagmaSourceBelow;
    public byte IsWaterQuenched;
    public byte SiphonPrimed;
    public byte BrakeEngaged;
    public byte ManualShedPulse;
    public byte Reserved;

    /// <summary>Reservoir magma temperature in Celsius.</summary>
    public readonly float ReservoirTempC => SimulationConstants.KelvinToCelsius(ReservoirMagmaTempK);

    /// <summary>True when magma is actively flowing over the siphon weir into the paddlewheel.</summary>
    public readonly bool IsSiphoning =>
        IsActive != 0 && IsWaterQuenched == 0 && SiphonPrimed != 0 && MagmaMassFlowKgPerSec >= 1.5f;

    /// <summary>Normalized slag crust loading [0..1] against maximum 45mm blade buildup.</summary>
    public readonly float SlagCrustLoad01 =>
        Math.Clamp(SlagCrustThicknessMm / MagmaSiphonWheelEngine.MaxSlagThicknessMm, 0.0f, 1.0f);
}

/// <summary>
/// Unmanaged rising basalt heat-exchanger thermal plume emitted above a magma siphon wheel.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltExchangerPlumeNode
{
    public uint SourceWheelId;
    public Vector3 Origin;
    public Vector3 Apex;
    public float RadiusMeters;
    public float UpwardVelocityMps;
    public float DraftDensity01;
    public float ThermalGlow01;
    public float PlumeTempK;
    public float AgeSec;
    public float MaxLifeSec;
    public byte IsSurgePlume;
    public byte IsActive;
    public ushort Reserved;
}

/// <summary>
/// Unmanaged obsidian slag-crust shard shed from the paddlewheel and sliding down the basalt slag flume.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ObsidianSlagShardNode
{
    public uint SourceWheelId;
    public Vector3 WorldPosition;
    public Vector3 Velocity;
    public float MassKg;
    public float Glow01;
    public float FlumeProgress01;
    public float AgeSec;
    public float MaxLifeSec;
    public byte IsActive;
    public byte Reserved0;
    public ushort Reserved1;
}

/// <summary>
/// Fixed unmanaged telemetry event emitted by <see cref="MagmaSiphonWheelEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagmaSiphonWheelEvent
{
    public ulong MicroTickIndex;
    public uint WheelId;
    public Vector3 WorldPosition;
    public float Magnitude;
    public float AngularVelocityRadPerSec;
    public float TempK;
    public MagmaSiphonWheelEventKind Kind;
    public byte Reserved;
}

/// <summary>
/// Unmanaged per-tick telemetry summary emitted by <see cref="MagmaSiphonWheelEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagmaSiphonWheelSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveWheelCount;
    public int SpinningWheelCount;
    public int SheddingWheelCount;
    public int QuenchedWheelCount;
    public int ActivePlumeCount;
    public int ActiveShardCount;
    public int EventCount;
    public uint TotalSlagShardsShed;
    public float MeanHeadPressureKPa;
    public float PeakHeadPressureKPa;
    public float MeanAngularVelocityRadPerSec;
    public float TotalShaftPowerWatts;
    public float TotalHeatExchangedWatts;
    public float TotalObsidianSlagShedKg;
    public float PeakAcousticSplDb;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated snapshot packet exchanged lock-free through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class MagmaSiphonWheelSnapshot
{
    public bool Initialized;
    public MagmaSiphonWheelSnapshotFrame Frame;
    public readonly MagmaSiphonWheelNode[] Wheels =
        new MagmaSiphonWheelNode[MagmaSiphonWheelEngine.MaxWheels];
    public readonly BasaltExchangerPlumeNode[] Plumes =
        new BasaltExchangerPlumeNode[MagmaSiphonWheelEngine.MaxPlumes];
    public readonly ObsidianSlagShardNode[] Shards =
        new ObsidianSlagShardNode[MagmaSiphonWheelEngine.MaxShards];
    public readonly MagmaSiphonWheelEvent[] Events =
        new MagmaSiphonWheelEvent[MagmaSiphonWheelEngine.MaxEvents];
    public int WheelCount;
    public int PlumeCount;
    public int ShardCount;
    public int EventCount;

    public void CopyFrom(
        in MagmaSiphonWheelSnapshotFrame frame,
        ReadOnlySpan<MagmaSiphonWheelNode> sourceWheels,
        ReadOnlySpan<BasaltExchangerPlumeNode> sourcePlumes,
        ReadOnlySpan<ObsidianSlagShardNode> sourceShards,
        ReadOnlySpan<MagmaSiphonWheelEvent> sourceEvents)
    {
        Initialized = true;
        Frame = frame;

        int wCount = Math.Min(sourceWheels.Length, Wheels.Length);
        sourceWheels.Slice(0, wCount).CopyTo(Wheels);
        WheelCount = wCount;

        int pCount = Math.Min(sourcePlumes.Length, Plumes.Length);
        sourcePlumes.Slice(0, pCount).CopyTo(Plumes);
        PlumeCount = pCount;

        int sCount = Math.Min(sourceShards.Length, Shards.Length);
        sourceShards.Slice(0, sCount).CopyTo(Shards);
        ShardCount = sCount;

        int eCount = Math.Min(sourceEvents.Length, Events.Length);
        sourceEvents.Slice(0, eCount).CopyTo(Events);
        EventCount = eCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Magma Siphon Paddlewheel, Basalt Heat Exchanger,
/// and Obsidian Slag Flume engine coupled to <see cref="IVoxelVolume"/>,
/// <see cref="UnifiedPotentialField"/>, <see cref="DfThermodynamicsEngine"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class MagmaSiphonWheelEngine
{
    public const int MaxWheels = 16;
    public const int MaxPlumes = 32;
    public const int MaxShards = 48;
    public const int MaxEvents = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float AmbientCavernTempK = 292.15f;
    public const float DefaultReservoirMagmaTempK = 1420.0f;
    public const float MinMagmaTempK = 980.0f;
    public const float MaxMagmaTempK = 1750.0f;

    public const float DefaultSiphonHeadMeters = 2.65f;
    public const float DefaultChannelLengthMeters = 3.20f;
    public const float DefaultChannelWidthMeters = 0.72f;
    public const float DefaultWheelRadiusMeters = 1.15f;
    public const float MinWheelRadiusMeters = 0.65f;
    public const float MaxWheelRadiusMeters = 2.10f;
    public const float DefaultWheelMassKg = 680.0f;
    public const float MinWheelMassKg = 240.0f;
    public const float MaxWheelMassKg = 1800.0f;
    public const float DefaultTargetMaxAngularVelRadPerSec = 5.40f;
    public const float MaxAngularVelocityRadPerSec = 12.5f;
    public const float MaxSlagThicknessMm = 45.0f;
    public const float AutoSlagShedThresholdMm = 26.0f;

    private const float GravityMps2 = 9.81f;
    private const float ReferenceMagmaDensityKgM3 = 2650.0f;
    private const float MagmaSpecificHeatJPerKgK = 1150.0f;
    private const float AcousticReferencePowerWatts = 1.0e-12f;
    private const byte FluxSourcePillarId = 28;

    private readonly MagmaSiphonWheelNode[] _wheels = new MagmaSiphonWheelNode[MaxWheels];
    private readonly BasaltExchangerPlumeNode[] _plumes = new BasaltExchangerPlumeNode[MaxPlumes];
    private readonly ObsidianSlagShardNode[] _shards = new ObsidianSlagShardNode[MaxShards];
    private readonly MagmaSiphonWheelEvent[] _events = new MagmaSiphonWheelEvent[MaxEvents];

    private int _wheelCount;
    private int _plumeCursor;
    private int _shardCursor;
    private int _eventCount;
    private uint _nextWheelId = 1u;
    private MagmaSiphonWheelSnapshotFrame _latestFrame;

    private readonly MagmaSiphonWheelSnapshot _backBufferA = new();
    private readonly MagmaSiphonWheelSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<MagmaSiphonWheelSnapshot> _snapshotBuffer;
    private bool _useBufferA;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private DfThermodynamicsEngine? _dfThermo;
    private Vector3 _thermoGridAnchorWorld;

    public MagmaSiphonWheelEngine()
    {
        _backBufferA.Initialized = true;
        _snapshotBuffer = new DoubleBufferedSnapshot<MagmaSiphonWheelSnapshot>(_backBufferA);
    }

    public int WheelCount => _wheelCount;
    public int EventCount => _eventCount;
    public Vector3 ThermoGridAnchorWorld => _thermoGridAnchorWorld;
    public ref readonly MagmaSiphonWheelSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<MagmaSiphonWheelNode> Wheels => _wheels.AsSpan(0, _wheelCount);
    public ReadOnlySpan<BasaltExchangerPlumeNode> Plumes => _plumes;
    public ReadOnlySpan<ObsidianSlagShardNode> Shards => _shards;
    public ReadOnlySpan<MagmaSiphonWheelEvent> RecentEvents => _events.AsSpan(0, _eventCount);
    public DoubleBufferedSnapshot<MagmaSiphonWheelSnapshot> SnapshotBuffer => _snapshotBuffer;

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void AttachDfThermodynamics(DfThermodynamicsEngine? dfThermo, Vector3 gridAnchorWorld = default)
    {
        _dfThermo = dfThermo;
        if (IsFiniteVector(gridAnchorWorld))
        {
            _thermoGridAnchorWorld = gridAnchorWorld;
        }
    }

    public void SetThermoGridAnchor(Vector3 gridAnchorWorld)
    {
        if (IsFiniteVector(gridAnchorWorld))
        {
            _thermoGridAnchorWorld = gridAnchorWorld;
        }
    }

    public void Reset()
    {
        Array.Clear(_wheels, 0, _wheels.Length);
        Array.Clear(_plumes, 0, _plumes.Length);
        Array.Clear(_shards, 0, _shards.Length);
        Array.Clear(_events, 0, _events.Length);

        _wheelCount = 0;
        _plumeCursor = 0;
        _shardCursor = 0;
        _eventCount = 0;
        _nextWheelId = 1u;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<MagmaSiphonWheelNode>.Empty,
            ReadOnlySpan<BasaltExchangerPlumeNode>.Empty,
            ReadOnlySpan<ObsidianSlagShardNode>.Empty,
            ReadOnlySpan<MagmaSiphonWheelEvent>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<MagmaSiphonWheelNode>.Empty,
            ReadOnlySpan<BasaltExchangerPlumeNode>.Empty,
            ReadOnlySpan<ObsidianSlagShardNode>.Empty,
            ReadOnlySpan<MagmaSiphonWheelEvent>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterWheel(
        Vector3 position,
        float facingYawRad = 0.0f,
        float wheelRadiusMeters = DefaultWheelRadiusMeters,
        float wheelMassKg = DefaultWheelMassKg,
        float initialMagmaTempK = DefaultReservoirMagmaTempK,
        float siphonValveAperture01 = 0.85f,
        float targetMaxAngularVelRadPerSec = DefaultTargetMaxAngularVelRadPerSec,
        MagmaSiphonDiscipline discipline = MagmaSiphonDiscipline.RunestoneWeir)
    {
        if (!IsFiniteVector(position) || _wheelCount >= MaxWheels)
        {
            return 0u;
        }

        float safeYaw = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f;
        float safeRadius = Math.Clamp(
            float.IsFinite(wheelRadiusMeters) ? wheelRadiusMeters : DefaultWheelRadiusMeters,
            MinWheelRadiusMeters,
            MaxWheelRadiusMeters);
        float safeMass = Math.Clamp(
            float.IsFinite(wheelMassKg) ? wheelMassKg : DefaultWheelMassKg,
            MinWheelMassKg,
            MaxWheelMassKg);
        float safeTempK = Math.Clamp(
            float.IsFinite(initialMagmaTempK) ? initialMagmaTempK : DefaultReservoirMagmaTempK,
            MinMagmaTempK,
            MaxMagmaTempK);
        float safeValve = Math.Clamp(
            float.IsFinite(siphonValveAperture01) ? siphonValveAperture01 : 0.85f,
            0.0f,
            1.0f);
        float safeMaxOmega = Math.Clamp(
            float.IsFinite(targetMaxAngularVelRadPerSec) ? targetMaxAngularVelRadPerSec : DefaultTargetMaxAngularVelRadPerSec,
            1.2f,
            MaxAngularVelocityRadPerSec);

        float inertia = 0.55f * safeMass * safeRadius * safeRadius;
        bool open = discipline != MagmaSiphonDiscipline.ValveClosed && safeValve > 0.05f;
        float initOmega = open ? 1.85f : 0.0f;

        uint id = _nextWheelId++;
        int idx = _wheelCount++;
        _wheels[idx] = new MagmaSiphonWheelNode
        {
            WheelId = id,
            Position = position,
            FacingYawRad = safeYaw,
            SiphonHeadHeightMeters = DefaultSiphonHeadMeters,
            ChannelLengthMeters = DefaultChannelLengthMeters,
            ChannelWidthMeters = DefaultChannelWidthMeters,
            PaddleWheelRadiusMeters = safeRadius,
            ReservoirMagmaTempK = safeTempK,
            ExhaustMagmaTempK = MathF.Max(MinMagmaTempK, safeTempK - 185.0f),
            AmbientCavernTempK = AmbientCavernTempK,
            MagmaDensityKgM3 = ReferenceMagmaDensityKgM3,
            MagmaViscosityPaS = ComputeMagmaViscosityPaS(safeTempK),
            SiphonValveAperture01 = safeValve,
            ConvectionHeadPressureKPa = 0.0f,
            MagmaMassFlowKgPerSec = 0.0f,
            SiphonJetVelocityMps = 0.0f,
            FlumeLevel01 = open ? 0.55f : 0.0f,
            WheelMassKg = safeMass,
            WheelInertiaKgM2 = inertia,
            WheelAngleRad = 0.0f,
            AngularVelocityRadPerSec = initOmega,
            TargetMaxAngularVelRadPerSec = safeMaxOmega,
            HydrodynamicTorqueNm = 0.0f,
            ViscousDragTorqueNm = 0.0f,
            BearingFrictionTorqueNm = 8.5f,
            BrakeTorqueNm = 0.0f,
            NetShaftTorqueNm = 0.0f,
            ShaftPowerWatts = 0.0f,
            FlywheelKineticEnergyJ = 0.5f * inertia * initOmega * initOmega,
            SlagCrustThicknessMm = 6.5f,
            SlagCrustMassKg = 4.8f,
            SlagShedRateKgPerSec = 0.0f,
            TotalObsidianSlagShedKg = 0.0f,
            SlagShardCountShed = 0u,
            FlumeSlopeRad = 0.32f,
            FlumeDischargeVelocityMps = 1.6f,
            SlagChiselPulse01 = 0.0f,
            HeatExchangerEfficiency01 = 0.72f,
            HeatExchangedWatts = 0.0f,
            PlumeDraftVelocityMps = 0.0f,
            ExchangerWallTempK = AmbientCavernTempK + 240.0f,
            AcousticHumSplDb = 0.0f,
            AcousticPowerWatts = 0.0f,
            CoupledVoxelsCount = 0,
            Discipline = discipline,
            OperationalState = open ? MagmaSiphonWheelMode.SiphonFlowing : MagmaSiphonWheelMode.SealedIdle,
            SlagState = ObsidianSlagState.Glazing,
            IsActive = 1,
            IsAnchoredInBasalt = 1,
            HasMagmaSourceBelow = 1,
            IsWaterQuenched = 0,
            SiphonPrimed = open ? (byte)1 : (byte)0,
            BrakeEngaged = 0,
            ManualShedPulse = 0,
            Reserved = 0
        };

        return id;
    }

    public bool SetDiscipline(uint wheelId, MagmaSiphonDiscipline discipline)
    {
        int idx = FindWheelIndex(wheelId);
        if (idx < 0) return false;
        _wheels[idx].Discipline = discipline;
        return true;
    }

    public bool SetValveAperture(uint wheelId, float aperture01)
    {
        int idx = FindWheelIndex(wheelId);
        if (idx < 0) return false;
        ref MagmaSiphonWheelNode w = ref _wheels[idx];
        w.SiphonValveAperture01 = Math.Clamp(float.IsFinite(aperture01) ? aperture01 : 0.85f, 0.0f, 1.0f);
        EmitEvent(0UL, wheelId, w.Position, w.SiphonValveAperture01, w.AngularVelocityRadPerSec, w.ReservoirMagmaTempK, MagmaSiphonWheelEventKind.WeirAdjusted);
        return true;
    }

    public bool SetReservoirTemp(uint wheelId, float tempK)
    {
        int idx = FindWheelIndex(wheelId);
        if (idx < 0) return false;
        if (float.IsFinite(tempK))
        {
            _wheels[idx].ReservoirMagmaTempK = Math.Clamp(tempK, MinMagmaTempK, MaxMagmaTempK);
        }
        return true;
    }

    public bool TriggerSlagShed(uint wheelId)
    {
        int idx = FindWheelIndex(wheelId);
        if (idx < 0) return false;
        _wheels[idx].ManualShedPulse = 1;
        return true;
    }

    public bool TriggerManualBrake(uint wheelId, bool engaged)
    {
        int idx = FindWheelIndex(wheelId);
        if (idx < 0) return false;
        _wheels[idx].BrakeEngaged = engaged ? (byte)1 : (byte)0;
        return true;
    }

    public bool SetTargetAngularSpeed(uint wheelId, float maxRadPerSec)
    {
        int idx = FindWheelIndex(wheelId);
        if (idx < 0) return false;
        _wheels[idx].TargetMaxAngularVelRadPerSec = Math.Clamp(
            float.IsFinite(maxRadPerSec) ? maxRadPerSec : DefaultTargetMaxAngularVelRadPerSec,
            1.2f,
            MaxAngularVelocityRadPerSec);
        return true;
    }

    /// <summary>
    /// Resolves physical Hero collision against the basalt siphon plinth, spinning stone paddlewheel,
    /// basalt heat-exchanger manifold housing, angled obsidian slag flume, and rising thermal plume.
    /// </summary>
    public bool ResolveHeroCollision(
        ref Vector3 heroPosition,
        ref Vector3 heroVelocity,
        ref bool isGrounded,
        float heroRadius = 0.35f,
        float heroHeight = 1.75f,
        ulong microTickIndex = 0UL)
    {
        bool touched = false;
        float safeRadius = Math.Clamp(heroRadius, 0.15f, 1.2f);
        float safeHeight = Math.Clamp(heroHeight, 0.8f, 3.0f);

        Span<MagmaSiphonWheelNode> wheels = _wheels.AsSpan(0, _wheelCount);
        for (int i = 0; i < wheels.Length; i++)
        {
            ref MagmaSiphonWheelNode w = ref wheels[i];
            if (w.IsActive == 0) continue;

            // Transform Hero offset into wheel-local coordinates (aligned with FacingYawRad)
            float cosY = MathF.Cos(-w.FacingYawRad);
            float sinY = MathF.Sin(-w.FacingYawRad);
            float wx = heroPosition.X - w.Position.X;
            float wy = heroPosition.Y - w.Position.Y;
            float wz = heroPosition.Z - w.Position.Z;

            float lx = (wx * cosY) - (wz * sinY);
            float lz = (wx * sinY) + (wz * cosY);

            // 1. Solid Basalt Siphon Weir Plinth & Sump Apron (X in [-1.45, 1.45], Z in [-1.1, 1.1], Y in [0, 0.88])
            if (wy >= -0.2f && wy <= 0.92f &&
                MathF.Abs(lx) < 1.48f + safeRadius &&
                MathF.Abs(lz) < 1.12f + safeRadius)
            {
                if (wy >= 0.58f && heroVelocity.Y <= 0.45f)
                {
                    heroPosition.Y = w.Position.Y + 0.92f;
                    if (heroVelocity.Y < 0.0f) heroVelocity.Y = 0.0f;
                    isGrounded = true;
                    touched = true;
                }
                else
                {
                    float penX = (1.48f + safeRadius) - MathF.Abs(lx);
                    float penZ = (1.12f + safeRadius) - MathF.Abs(lz);
                    float pushLocalX = penX < penZ ? MathF.CopySign(penX, lx) : 0.0f;
                    float pushLocalZ = penZ <= penX ? MathF.CopySign(penZ, lz) : 0.0f;

                    float invCos = MathF.Cos(w.FacingYawRad);
                    float invSin = MathF.Sin(w.FacingYawRad);
                    heroPosition.X += (pushLocalX * invCos) - (pushLocalZ * invSin);
                    heroPosition.Z += (pushLocalX * invSin) + (pushLocalZ * invCos);
                    touched = true;
                }
            }

            // 2. Spinning Stone Paddlewheel Sweep (centered at local (0, 1.95, 0), axis along local Z)
            float dyWheel = (wy + (safeHeight * 0.45f)) - 1.95f;
            float wheelRadReach = w.PaddleWheelRadiusMeters + safeRadius;
            if (MathF.Abs(lz) < 0.62f + safeRadius &&
                ((lx * lx) + (dyWheel * dyWheel)) < wheelRadReach * wheelRadReach)
            {
                float rDist = MathF.Sqrt(MathF.Max(1e-5f, (lx * lx) + (dyWheel * dyWheel)));
                float nxLocal = lx / rDist;
                float nyLocal = dyWheel / rDist;

                // Push outside wheel rim
                float pushR = wheelRadReach - rDist;
                if (pushR > 0.0f)
                {
                    float invCos = MathF.Cos(w.FacingYawRad);
                    float invSin = MathF.Sin(w.FacingYawRad);
                    heroPosition.X += (nxLocal * pushR) * invCos;
                    heroPosition.Y += nyLocal * pushR;
                    heroPosition.Z += (nxLocal * pushR) * invSin;
                }

                // Tangential paddlewheel impulse & angular momentum transfer
                if (w.AngularVelocityRadPerSec > 0.4f)
                {
                    float txLocal = -nyLocal;
                    float tyLocal = nxLocal;
                    float tipSpeed = Math.Clamp(w.AngularVelocityRadPerSec * rDist * 0.65f, 0.5f, 6.2f);
                    float invCos = MathF.Cos(w.FacingYawRad);
                    float invSin = MathF.Sin(w.FacingYawRad);
                    heroVelocity.X += (txLocal * tipSpeed) * invCos * FixedDeltaTime * 9.0f;
                    heroVelocity.Y += (tyLocal * tipSpeed + 0.8f) * FixedDeltaTime * 9.0f;
                    heroVelocity.Z += (txLocal * tipSpeed) * invSin * FixedDeltaTime * 9.0f;
                    w.AngularVelocityRadPerSec = MathF.Max(0.0f, w.AngularVelocityRadPerSec - (0.28f * FixedDeltaTime));
                    if ((microTickIndex % 15UL) == 0UL)
                    {
                        EmitEvent(microTickIndex, w.WheelId, heroPosition, tipSpeed, w.AngularVelocityRadPerSec, w.ReservoirMagmaTempK, MagmaSiphonWheelEventKind.HeroContactTorque);
                    }
                }
                touched = true;
            }

            // 3. Basalt Heat-Exchanger Manifold Tower at local (-1.25, 0..3.4, 0)
            float hx = lx + 1.25f;
            float hz = lz;
            float hDistSq = (hx * hx) + (hz * hz);
            const float exchangerR = 0.66f;
            if (wy >= 0.0f && wy <= 3.55f && hDistSq < (exchangerR + safeRadius) * (exchangerR + safeRadius))
            {
                float hDist = MathF.Sqrt(MathF.Max(1e-5f, hDistSq));
                float pushH = (exchangerR + safeRadius) - hDist;
                float nLx = hDist > 1e-4f ? hx / hDist : 1.0f;
                float nLz = hDist > 1e-4f ? hz / hDist : 0.0f;
                float invCos = MathF.Cos(w.FacingYawRad);
                float invSin = MathF.Sin(w.FacingYawRad);
                heroPosition.X += ((nLx * invCos) - (nLz * invSin)) * pushH;
                heroPosition.Z += ((nLx * invSin) + (nLz * invCos)) * pushH;
                touched = true;
            }

            // 4. Buoyant Basalt Heat-Exchanger Thermal Plume Lift above (-1.25, 3.55..8.5, 0)
            if (w.PlumeDraftVelocityMps >= 1.2f && wy >= 3.3f && wy <= 8.5f && hDistSq <= 1.25f * 1.25f)
            {
                float fade = 1.0f - Math.Clamp((wy - 3.3f) / 5.2f, 0.0f, 1.0f);
                float lift = Math.Clamp(w.PlumeDraftVelocityMps * 0.95f * fade, 0.0f, 10.5f);
                if (heroVelocity.Y < lift * 0.55f)
                {
                    heroVelocity.Y += lift * FixedDeltaTime * 1.35f;
                    isGrounded = false;
                    touched = true;
                }
            }
        }

        return touched;
    }

    /// <summary>
    /// Advances all magma siphon paddlewheels, basalt heat exchangers, obsidian slag flumes,
    /// thermal plumes, and shed obsidian shards by one 60 Hz micro-tick (0-byte steady-state GC).
    /// </summary>
    public void Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        UnifiedPotentialField? unifiedField = null,
        DfThermodynamicsEngine? dfThermo = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;
        dfThermo ??= _dfThermo;

        _eventCount = 0;
        StepActivePlumes(FixedDeltaTime);
        StepActiveSlagShards(FixedDeltaTime);

        Span<MagmaSiphonWheelNode> wheels = _wheels.AsSpan(0, _wheelCount);
        for (int i = 0; i < wheels.Length; i++)
        {
            ref MagmaSiphonWheelNode w = ref wheels[i];
            if (w.IsActive == 0) continue;

            w.CoupledVoxelsCount = 0;
            bool manualShed = w.ManualShedPulse != 0;
            w.ManualShedPulse = 0;

            int bx = (int)MathF.Floor(w.Position.X);
            int by = (int)MathF.Floor(w.Position.Y);
            int bz = (int)MathF.Floor(w.Position.Z);

            // 1. Sample IVoxelVolume for basalt anchoring, subterranean magma reservoir, water quench, & chimney clearance
            float ambientSumK = 0.0f;
            float ambientCount = 0.0f;
            bool anchoredBasalt = voxelVolume == null;
            bool magmaBelow = voxelVolume == null;
            bool waterQuench = false;
            int blockedFlueVoxels = 0;

            if (voxelVolume != null)
            {
                Voxel baseVoxel = voxelVolume.GetVoxel(bx, by - 1, bz);
                w.CoupledVoxelsCount++;
                if (baseVoxel.IsSolid)
                {
                    MaterialCategory cat = MaterialRegistry.GetProperties(baseVoxel.Material).Category;
                    anchoredBasalt =
                        baseVoxel.Material == MaterialId.RockBasalt ||
                        baseVoxel.Material == MaterialId.RockObsidian ||
                        cat == MaterialCategory.IgneousExtrusiveRock ||
                        cat == MaterialCategory.IgneousIntrusiveRock ||
                        cat == MaterialCategory.MetamorphicRock;
                }

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        Voxel sump = voxelVolume.GetVoxel(bx + dx, by - 2, bz + dz);
                        w.CoupledVoxelsCount++;
                        if (sump.Material == MaterialId.LiquidMagma || sump.TemperatureK >= 950)
                        {
                            magmaBelow = true;
                        }
                        if (sump.TemperatureK > 0)
                        {
                            ambientSumK += Math.Clamp((float)sump.TemperatureK, 240.0f, 1650.0f);
                            ambientCount += 1.0f;
                        }

                        Voxel deck = voxelVolume.GetVoxel(bx + dx, by, bz + dz);
                        w.CoupledVoxelsCount++;
                        if (deck.IsFluid && deck.Material == MaterialId.LiquidWater && deck.FluidDepth1To7 >= 3)
                        {
                            waterQuench = true;
                        }
                    }
                }

                for (int dy = 2; dy <= 4; dy++)
                {
                    Voxel flue = voxelVolume.GetVoxel(bx - 1, by + dy, bz);
                    w.CoupledVoxelsCount++;
                    if (flue.IsSolid) blockedFlueVoxels++;
                }
            }

            // 2. Sample UnifiedPotentialField, DfThermodynamicsEngine, and CausalFluxBus
            float externalThermalFlux = 0.0f;
            float externalHydroHeadFlux = 0.0f;

            if (unifiedField != null && unifiedField.TryGetCell(bx, by, bz, out UnifiedCellState uCell))
            {
                w.CoupledVoxelsCount++;
                if (float.IsFinite(uCell.TemperatureKelvin))
                {
                    ambientSumK += Math.Clamp(uCell.TemperatureKelvin, 240.0f, 1400.0f);
                    ambientCount += 1.0f;
                }
                if (float.IsFinite(uCell.WaterMassKg) && uCell.WaterMassKg > 520.0f)
                {
                    waterQuench = true;
                }
            }

            if (dfThermo != null)
            {
                int lx = Math.Clamp((int)MathF.Floor(w.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2), 0, dfThermo.SizeX - 1);
                int ly = Math.Clamp((int)MathF.Floor(w.Position.Y - _thermoGridAnchorWorld.Y) + 1, 0, dfThermo.SizeY - 1);
                int lz = Math.Clamp((int)MathF.Floor(w.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2), 0, dfThermo.SizeZ - 1);
                if (dfThermo.InBounds(lx, ly, lz))
                {
                    ref readonly DfThermalCell tCell = ref dfThermo.GetCell(lx, ly, lz);
                    float tK = Math.Clamp(UnifiedCellState.UristToKelvin(tCell.TemperatureUrist), 240.0f, 1500.0f);
                    ambientSumK += tK;
                    ambientCount += 1.0f;
                }
            }

            if (fluxBus != null)
            {
                float tf = fluxBus.Sample(w.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(tf) && tf > 0.0f) externalThermalFlux = Math.Clamp(tf, 0.0f, 25.0f);

                float hf = fluxBus.Sample(w.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (float.IsFinite(hf) && hf > 0.0f) externalHydroHeadFlux = Math.Clamp(hf, 0.0f, 25.0f);
            }

            float targetAmbientK = ambientCount > 0.0f
                ? Math.Clamp(ambientSumK / ambientCount, 240.0f, 650.0f)
                : AmbientCavernTempK;
            w.AmbientCavernTempK += (targetAmbientK - w.AmbientCavernTempK) * 0.08f;
            w.IsAnchoredInBasalt = anchoredBasalt ? (byte)1 : (byte)0;
            w.HasMagmaSourceBelow = magmaBelow ? (byte)1 : (byte)0;

            byte prevQuench = w.IsWaterQuenched;
            w.IsWaterQuenched = waterQuench ? (byte)1 : (byte)0;
            if (prevQuench == 0 && waterQuench)
            {
                EmitEvent(microTickIndex, w.WheelId, w.Position + new Vector3(0.0f, 1.2f, 0.0f), 1.0f, w.AngularVelocityRadPerSec, w.ReservoirMagmaTempK, MagmaSiphonWheelEventKind.WaterQuenchExplosion);
                if (unifiedField != null)
                {
                    unifiedField.AddFluidMass(bx, by + 1, bz, 0.0f, 0.0f, 18.0f);
                    unifiedField.AddThermalEnthalpy(bx, by + 1, bz, 1800.0f);
                }
                if (fluxBus != null)
                {
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        w.Position + new Vector3(0.0f, 1.5f, 0.0f),
                        6.5f,
                        12.0f,
                        microTickIndex,
                        CausalFluxKind.KineticShockwave,
                        FluxSourcePillarId));
                }
            }

            // 3. M1 & M2: Magma Siphon Convection Head Pressure & Channel Hydraulics
            StepMagmaSiphonHydraulics(ref w, microTickIndex, externalThermalFlux, externalHydroHeadFlux);

            // 4. M1: Stone Paddlewheel Torque, Rotational Integration & Obsidian Slag-Crust Accretion/Shedding
            bool shardShedThisTick = StepPaddleWheelAndSlagFlume(ref w, microTickIndex, manualShed);

            // 5. M2: Basalt Heat-Exchanger Plume & World Thermal Coupling
            StepBasaltHeatExchanger(ref w, microTickIndex, blockedFlueVoxels);

            // 6. Push Thermal Enthalpy, DfThermodynamics, & CausalFluxBus Emissions
            if (dfThermo != null && (microTickIndex % 4UL) == 0UL)
            {
                int lx = Math.Clamp((int)MathF.Floor(w.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2), 0, dfThermo.SizeX - 1);
                int ly = Math.Clamp((int)MathF.Floor(w.Position.Y + 2.0f - _thermoGridAnchorWorld.Y), 0, dfThermo.SizeY - 1);
                int lz = Math.Clamp((int)MathF.Floor(w.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2), 0, dfThermo.SizeZ - 1);
                if (dfThermo.InBounds(lx, ly, lz))
                {
                    ref DfThermalCell tCell = ref dfThermo.GetCell(lx, ly, lz);
                    float exchangerOutK = Math.Clamp(w.ExchangerWallTempK, 250.0f, 1280.0f);
                    float targetUrist = UnifiedCellState.KelvinToUrist(exchangerOutK);
                    tCell.TemperatureUrist += (targetUrist - tCell.TemperatureUrist) * 0.18f;
                }
            }

            if (unifiedField != null && w.HeatExchangedWatts > 50.0f && (microTickIndex % 8UL) == 0UL)
            {
                unifiedField.AddThermalEnthalpy(bx, by + 2, bz, Math.Clamp(w.HeatExchangedWatts * 0.04f, 15.0f, 3200.0f));
                if (shardShedThisTick)
                {
                    unifiedField.AddElasticStress(bx, by, bz, 420.0f, 0.0f, 0.12f);
                }
            }

            if (fluxBus != null && w.IsSiphoning && (microTickIndex % 16UL) == 0UL)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    w.Position + new Vector3(-1.25f, 3.4f, 0.0f),
                    Math.Clamp((w.HeatExchangedWatts * 0.00018f) + (w.PlumeDraftVelocityMps * 0.22f), 0.35f, 10.5f),
                    15.0f,
                    microTickIndex,
                    CausalFluxKind.Thermal,
                    FluxSourcePillarId));
            }

            if (shardShedThisTick && fluxBus != null)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    w.Position + new Vector3(1.1f, 0.8f, 0.0f),
                    2.6f,
                    8.5f,
                    microTickIndex,
                    CausalFluxKind.SeismicStrain,
                    FluxSourcePillarId));
            }

            // 7. Emit visible basalt heat-exchanger thermal plume periodically
            if (w.PlumeDraftVelocityMps >= 1.25f &&
                (microTickIndex % (w.Discipline == MagmaSiphonDiscipline.HighHeadOverdrive ? 10UL : 20UL)) == 0UL)
            {
                float invCos = MathF.Cos(w.FacingYawRad);
                float invSin = MathF.Sin(w.FacingYawRad);
                Vector3 plumeOrigin = w.Position + new Vector3(-1.25f * invCos, 3.45f, -1.25f * invSin);
                float heat01 = Math.Clamp((w.ExchangerWallTempK - w.AmbientCavernTempK) / 620.0f, 0.08f, 1.0f);
                SpawnExchangerPlume(
                    w.WheelId,
                    plumeOrigin,
                    w.PlumeDraftVelocityMps * 0.62f,
                    Math.Clamp(w.HeatExchangerEfficiency01 * 0.92f, 0.18f, 1.0f),
                    heat01,
                    w.ExchangerWallTempK,
                    isSurge: w.Discipline == MagmaSiphonDiscipline.HighHeadOverdrive || w.PlumeDraftVelocityMps > 9.0f);
            }

            ClassifyOperationalState(ref w);
        }

        PublishSnapshot(microTickIndex);
    }

    public void CaptureSnapshot(MagmaSiphonWheelSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _wheels.AsSpan(0, _wheelCount),
            _plumes,
            _shards,
            _events.AsSpan(0, _eventCount));
    }

    private void StepMagmaSiphonHydraulics(
        ref MagmaSiphonWheelNode w,
        ulong microTickIndex,
        float externalThermalFlux,
        float externalHydroHeadFlux)
    {
        float targetReservoirK = w.IsWaterQuenched != 0
            ? MathF.Max(MinMagmaTempK, w.ReservoirMagmaTempK - 180.0f)
            : Math.Clamp((w.HasMagmaSourceBelow != 0 ? 1435.0f : 1260.0f) + (externalThermalFlux * 12.0f), MinMagmaTempK, MaxMagmaTempK);

        float adjustRate = w.IsWaterQuenched != 0 ? 0.85f : 0.04f;
        w.ReservoirMagmaTempK += (targetReservoirK - w.ReservoirMagmaTempK) * adjustRate * FixedDeltaTime;
        w.MagmaViscosityPaS = ComputeMagmaViscosityPaS(w.ReservoirMagmaTempK);

        bool valveClosed = w.Discipline == MagmaSiphonDiscipline.ValveClosed || w.SiphonValveAperture01 <= 0.04f;
        if (valveClosed || w.IsWaterQuenched != 0)
        {
            w.SiphonPrimed = 0;
            w.ConvectionHeadPressureKPa += (0.0f - w.ConvectionHeadPressureKPa) * 0.18f;
            w.MagmaMassFlowKgPerSec += (0.0f - w.MagmaMassFlowKgPerSec) * 0.20f;
            w.SiphonJetVelocityMps = 0.0f;
            w.FlumeLevel01 = MathF.Max(0.0f, w.FlumeLevel01 - (0.35f * FixedDeltaTime));
            return;
        }

        byte prevPrimed = w.SiphonPrimed;
        w.SiphonPrimed = 1;
        if (prevPrimed == 0)
        {
            EmitEvent(microTickIndex, w.WheelId, w.Position, w.SiphonValveAperture01, w.AngularVelocityRadPerSec, w.ReservoirMagmaTempK, MagmaSiphonWheelEventKind.SiphonPrimed);
        }

        // Convection head pressure: thermal buoyancy + hydrostatic siphon elevation head + external pressure flux
        float thermalDeltaK = MathF.Max(50.0f, w.ReservoirMagmaTempK - w.AmbientCavernTempK);
        float thermalExpansionBoost = 1.0f + (0.00038f * thermalDeltaK);
        float disciplineMult = w.Discipline == MagmaSiphonDiscipline.HighHeadOverdrive ? 1.28f : 1.0f;
        float surgeWave = 1.0f + (0.07f * MathF.Sin((microTickIndex * 0.04f) + (w.WheelId * 1.3f)));

        float headPa = (w.MagmaDensityKgM3 * GravityMps2 * w.SiphonHeadHeightMeters * 0.34f * thermalExpansionBoost * disciplineMult * surgeWave)
                     + (externalHydroHeadFlux * 1200.0f);
        float targetHeadKPa = Math.Clamp(headPa * 0.001f * w.SiphonValveAperture01, 0.0f, 185.0f);
        w.ConvectionHeadPressureKPa += (targetHeadKPa - w.ConvectionHeadPressureKPa) * 0.14f;

        // Torricelli / Darcy-Weisbach siphon discharge damped by magma viscosity
        float viscosityDamping = 1.0f / (1.0f + (0.045f * w.MagmaViscosityPaS));
        float targetJetVelMps = Math.Clamp(
            MathF.Sqrt(MathF.Max(0.0f, (2.0f * w.ConvectionHeadPressureKPa * 1000.0f) / w.MagmaDensityKgM3)) * viscosityDamping,
            0.0f,
            9.5f);
        w.SiphonJetVelocityMps += (targetJetVelMps - w.SiphonJetVelocityMps) * 0.18f;

        float weirAreaM2 = w.ChannelWidthMeters * 0.24f * w.SiphonValveAperture01;
        w.MagmaMassFlowKgPerSec = w.MagmaDensityKgM3 * weirAreaM2 * w.SiphonJetVelocityMps * 0.14f;
        w.FlumeLevel01 = Math.Clamp(w.MagmaMassFlowKgPerSec / 180.0f, 0.08f, 1.0f);
    }

    private bool StepPaddleWheelAndSlagFlume(
        ref MagmaSiphonWheelNode w,
        ulong microTickIndex,
        bool manualShed)
    {
        bool shedTriggered = false;

        // 1. Obsidian Slag-Crust Accretion on stone paddles during magma exposure
        if (w.IsSiphoning)
        {
            float coolingFactor = Math.Clamp((1520.0f - w.ReservoirMagmaTempK) / 380.0f, 0.18f, 1.0f);
            float crustGainMmPerSec = (0.42f + (0.55f * coolingFactor)) * (0.45f + (0.55f * w.FlumeLevel01));
            w.SlagCrustThicknessMm = Math.Clamp(
                w.SlagCrustThicknessMm + (crustGainMmPerSec * FixedDeltaTime),
                0.0f,
                MaxSlagThicknessMm);
        }
        else if (w.IsWaterQuenched != 0 && w.SlagCrustThicknessMm > 1.0f)
        {
            // Thermal quench freezes crust rapidly then cracks it
            w.SlagCrustThicknessMm = Math.Clamp(w.SlagCrustThicknessMm + (1.2f * FixedDeltaTime), 0.0f, MaxSlagThicknessMm);
        }

        // Shedding trigger: manual chisel strike, AutoSlagPulse discipline, or mechanical rim shear at high crust thickness
        bool autoPulse = w.Discipline == MagmaSiphonDiscipline.AutoSlagPulse
            ? w.SlagCrustThicknessMm >= (AutoSlagShedThresholdMm * 0.68f)
            : w.SlagCrustThicknessMm >= AutoSlagShedThresholdMm;

        if ((manualShed || autoPulse || (w.IsWaterQuenched != 0 && w.SlagCrustThicknessMm >= 14.0f)) &&
            w.SlagCrustThicknessMm >= 5.0f)
        {
            float shedFraction = manualShed ? 0.82f : 0.65f;
            float shedMm = w.SlagCrustThicknessMm * shedFraction;
            float shedKg = MathF.Max(1.2f, shedMm * 0.85f * w.PaddleWheelRadiusMeters);
            w.SlagCrustThicknessMm = MathF.Max(0.0f, w.SlagCrustThicknessMm - shedMm);
            w.TotalObsidianSlagShedKg += shedKg;
            w.SlagShedRateKgPerSec = shedKg / FixedDeltaTime;
            w.SlagShardCountShed++;
            w.SlagChiselPulse01 = 1.0f;
            shedTriggered = true;

            SpawnObsidianSlagShard(ref w, shedKg);
            EmitEvent(
                microTickIndex,
                w.WheelId,
                w.Position + new Vector3(0.85f, 1.15f, 0.0f),
                shedKg,
                w.AngularVelocityRadPerSec,
                w.ReservoirMagmaTempK,
                MagmaSiphonWheelEventKind.SlagCrustShed);
        }
        else
        {
            w.SlagShedRateKgPerSec *= 0.85f;
            w.SlagChiselPulse01 = MathF.Max(0.0f, w.SlagChiselPulse01 - (2.4f * FixedDeltaTime));
        }

        w.SlagCrustMassKg = w.SlagCrustThicknessMm * 0.85f * w.PaddleWheelRadiusMeters;
        w.FlumeDischargeVelocityMps = Math.Clamp(
            1.4f + (MathF.Sin(w.FlumeSlopeRad) * 4.8f) + (w.AngularVelocityRadPerSec * 0.35f),
            0.8f,
            7.5f);

        // 2. Hydrodynamic Paddlewheel Torque (penalized by heavy obsidian slag crust buildup)
        float crustPenalty = 1.0f - (0.48f * w.SlagCrustLoad01);
        float bladeTipVel = w.AngularVelocityRadPerSec * w.PaddleWheelRadiusMeters;
        float relativeJetVel = MathF.Max(0.0f, w.SiphonJetVelocityMps - (bladeTipVel * 0.72f));
        w.HydrodynamicTorqueNm = w.IsSiphoning
            ? w.MagmaMassFlowKgPerSec * relativeJetVel * w.PaddleWheelRadiusMeters * 1.45f * crustPenalty
            : 0.0f;

        // 3. Viscous Magma Drag, Bearing Friction, & Runic Brake
        w.ViscousDragTorqueNm = w.IsSiphoning
            ? (0.28f * w.MagmaViscosityPaS * w.AngularVelocityRadPerSec * w.PaddleWheelRadiusMeters)
            : (0.45f * w.AngularVelocityRadPerSec);
        w.BearingFrictionTorqueNm = 6.5f + (2.1f * w.AngularVelocityRadPerSec) + (w.SlagCrustMassKg * 0.35f);

        float effectiveMaxOmega = w.Discipline == MagmaSiphonDiscipline.HighHeadOverdrive
            ? w.TargetMaxAngularVelRadPerSec * 1.28f
            : w.TargetMaxAngularVelRadPerSec;

        float overspeedBrake01 = w.Discipline == MagmaSiphonDiscipline.RunestoneWeir || w.Discipline == MagmaSiphonDiscipline.AutoSlagPulse
            ? Math.Clamp((w.AngularVelocityRadPerSec - effectiveMaxOmega) / 1.8f, 0.0f, 1.0f)
            : 0.0f;

        float brakeEngage01 = w.BrakeEngaged != 0 ? 1.0f : overspeedBrake01;
        w.BrakeTorqueNm = w.AngularVelocityRadPerSec > 0.01f
            ? (w.BrakeEngaged != 0 ? MathF.Max(650.0f, w.HydrodynamicTorqueNm + 850.0f) : 420.0f) * brakeEngage01
            : 0.0f;

        float resistTorqueNm = w.ViscousDragTorqueNm + w.BearingFrictionTorqueNm + w.BrakeTorqueNm;
        w.NetShaftTorqueNm = w.HydrodynamicTorqueNm - resistTorqueNm;

        float effectiveInertia = w.WheelInertiaKgM2 + (w.SlagCrustMassKg * w.PaddleWheelRadiusMeters * w.PaddleWheelRadiusMeters);
        float alpha = w.NetShaftTorqueNm / MathF.Max(25.0f, effectiveInertia);

        float prevOmega = w.AngularVelocityRadPerSec;
        w.AngularVelocityRadPerSec = Math.Clamp(
            w.AngularVelocityRadPerSec + (alpha * FixedDeltaTime),
            0.0f,
            MaxAngularVelocityRadPerSec);

        if (w.BrakeEngaged != 0 && w.AngularVelocityRadPerSec < 0.08f)
        {
            w.AngularVelocityRadPerSec = 0.0f;
        }

        if (prevOmega >= 0.45f && w.AngularVelocityRadPerSec < 0.15f && w.SlagCrustLoad01 >= 0.75f)
        {
            EmitEvent(microTickIndex, w.WheelId, w.Position, w.SlagCrustThicknessMm, w.AngularVelocityRadPerSec, w.ReservoirMagmaTempK, MagmaSiphonWheelEventKind.PaddleWheelStalled);
        }

        w.WheelAngleRad = (w.WheelAngleRad + (w.AngularVelocityRadPerSec * FixedDeltaTime)) % MathF.Tau;
        w.FlywheelKineticEnergyJ = 0.5f * effectiveInertia * w.AngularVelocityRadPerSec * w.AngularVelocityRadPerSec;
        w.ShaftPowerWatts = MathF.Max(0.0f, (w.HydrodynamicTorqueNm - w.ViscousDragTorqueNm - w.BearingFrictionTorqueNm) * w.AngularVelocityRadPerSec);

        // 4. Acoustic Cavern Hum
        float speedNorm = Math.Clamp(w.AngularVelocityRadPerSec / MaxAngularVelocityRadPerSec, 0.0f, 1.0f);
        float flowNorm = Math.Clamp(w.SiphonJetVelocityMps / 8.0f, 0.0f, 1.0f);
        w.AcousticPowerWatts = 0.0032f * ((speedNorm * speedNorm) + (flowNorm * flowNorm * 0.75f));
        w.AcousticHumSplDb = w.AcousticPowerWatts > AcousticReferencePowerWatts
            ? Math.Clamp(10.0f * MathF.Log10(w.AcousticPowerWatts / AcousticReferencePowerWatts), 0.0f, 114.0f)
            : 0.0f;

        // Classify SlagState
        if (w.SlagChiselPulse01 > 0.35f) w.SlagState = ObsidianSlagState.Shedding;
        else if (w.SlagCrustThicknessMm >= AutoSlagShedThresholdMm * 0.75f) w.SlagState = ObsidianSlagState.Encrusted;
        else if (w.SlagCrustThicknessMm >= 4.0f) w.SlagState = ObsidianSlagState.Glazing;
        else w.SlagState = ObsidianSlagState.CleanPaddles;

        return shedTriggered;
    }

    private void StepBasaltHeatExchanger(
        ref MagmaSiphonWheelNode w,
        ulong microTickIndex,
        int blockedFlueVoxels)
    {
        float blockage = Math.Clamp(1.0f - (blockedFlueVoxels * 0.25f), 0.12f, 1.0f);
        float flowFactor = w.IsSiphoning ? Math.Clamp(w.MagmaMassFlowKgPerSec / 110.0f, 0.15f, 1.0f) : 0.05f;
        float foulingPenalty = 1.0f - (0.28f * w.SlagCrustLoad01);
        w.HeatExchangerEfficiency01 = Math.Clamp(0.76f * blockage * foulingPenalty, 0.10f, 0.94f);

        float targetWallK = w.IsSiphoning
            ? Math.Clamp(w.AmbientCavernTempK + ((w.ReservoirMagmaTempK - w.AmbientCavernTempK) * 0.54f * flowFactor), w.AmbientCavernTempK, 1220.0f)
            : w.AmbientCavernTempK + 22.0f;
        w.ExchangerWallTempK += (targetWallK - w.ExchangerWallTempK) * 0.09f;

        float deltaTempK = MathF.Max(0.0f, w.ReservoirMagmaTempK - w.ExchangerWallTempK);
        w.HeatExchangedWatts = w.IsSiphoning
            ? w.MagmaMassFlowKgPerSec * MagmaSpecificHeatJPerKgK * 0.09f * w.HeatExchangerEfficiency01 * (deltaTempK / 750.0f)
            : MathF.Max(0.0f, (w.ExchangerWallTempK - w.AmbientCavernTempK) * 14.0f);

        w.ExhaustMagmaTempK = w.IsSiphoning
            ? MathF.Max(MinMagmaTempK, w.ReservoirMagmaTempK - (w.HeatExchangedWatts / MathF.Max(1.0f, w.MagmaMassFlowKgPerSec * MagmaSpecificHeatJPerKgK)))
            : MathF.Max(w.AmbientCavernTempK, w.ExhaustMagmaTempK - (12.0f * FixedDeltaTime));

        float buoyancyDeltaK = MathF.Max(0.0f, w.ExchangerWallTempK - w.AmbientCavernTempK);
        float targetDraft = 0.72f * blockage * MathF.Sqrt(MathF.Max(0.0f, 2.0f * GravityMps2 * 3.8f * (buoyancyDeltaK / MathF.Max(220.0f, w.AmbientCavernTempK))));
        w.PlumeDraftVelocityMps += (targetDraft - w.PlumeDraftVelocityMps) * 0.14f;

        if (w.PlumeDraftVelocityMps >= 9.0f && (microTickIndex % 55UL) == 0UL)
        {
            EmitEvent(
                microTickIndex,
                w.WheelId,
                w.Position + new Vector3(-1.25f, 3.4f, 0.0f),
                w.HeatExchangedWatts,
                w.AngularVelocityRadPerSec,
                w.ExchangerWallTempK,
                MagmaSiphonWheelEventKind.HeatPlumeBurst);
        }
    }

    private void StepActivePlumes(float dt)
    {
        for (int i = 0; i < _plumes.Length; i++)
        {
            ref BasaltExchangerPlumeNode p = ref _plumes[i];
            if (p.IsActive == 0) continue;

            p.AgeSec += dt;
            if (p.AgeSec >= p.MaxLifeSec)
            {
                p.IsActive = 0;
                continue;
            }

            float life01 = p.AgeSec / MathF.Max(0.1f, p.MaxLifeSec);
            p.Apex = new Vector3(
                p.Apex.X,
                p.Apex.Y + (p.UpwardVelocityMps * dt * (1.0f - (0.28f * life01))),
                p.Apex.Z);
            p.RadiusMeters += (0.24f + (0.20f * p.ThermalGlow01)) * dt;
            p.DraftDensity01 *= MathF.Exp(-0.80f * dt);
            p.PlumeTempK += (AmbientCavernTempK - p.PlumeTempK) * (0.52f * dt);
        }
    }

    private void StepActiveSlagShards(float dt)
    {
        for (int i = 0; i < _shards.Length; i++)
        {
            ref ObsidianSlagShardNode s = ref _shards[i];
            if (s.IsActive == 0) continue;

            s.AgeSec += dt;
            if (s.AgeSec >= s.MaxLifeSec)
            {
                s.IsActive = 0;
                continue;
            }

            s.WorldPosition += s.Velocity * dt;
            s.Velocity.Y = MathF.Max(-3.5f, s.Velocity.Y - (GravityMps2 * 0.25f * dt));
            s.FlumeProgress01 = Math.Clamp(s.AgeSec / MathF.Max(0.1f, s.MaxLifeSec), 0.0f, 1.0f);
            s.Glow01 *= MathF.Exp(-0.95f * dt);
        }
    }

    private void SpawnExchangerPlume(
        uint wheelId,
        Vector3 origin,
        float upwardVelMps,
        float draftDensity01,
        float thermalGlow01,
        float tempK,
        bool isSurge)
    {
        int slot = _plumeCursor;
        _plumeCursor = (_plumeCursor + 1) % MaxPlumes;
        _plumes[slot] = new BasaltExchangerPlumeNode
        {
            SourceWheelId = wheelId,
            Origin = origin,
            Apex = origin + new Vector3(0.0f, 0.72f, 0.0f),
            RadiusMeters = isSurge ? 0.78f : 0.56f,
            UpwardVelocityMps = Math.Clamp(upwardVelMps, 0.8f, 8.8f),
            DraftDensity01 = Math.Clamp(draftDensity01, 0.1f, 1.0f),
            ThermalGlow01 = Math.Clamp(thermalGlow01, 0.05f, 1.0f),
            PlumeTempK = tempK,
            AgeSec = 0.0f,
            MaxLifeSec = isSurge ? 2.2f : 1.75f,
            IsSurgePlume = isSurge ? (byte)1 : (byte)0,
            IsActive = 1,
            Reserved = 0
        };
    }

    private void SpawnObsidianSlagShard(ref MagmaSiphonWheelNode w, float massKg)
    {
        int slot = _shardCursor;
        _shardCursor = (_shardCursor + 1) % MaxShards;

        float cosY = MathF.Cos(w.FacingYawRad);
        float sinY = MathF.Sin(w.FacingYawRad);
        // Local offset (+0.85, +1.05, +0.25) at top of angled obsidian slag flume
        Vector3 spawnPos = w.Position + new Vector3(
            (0.85f * cosY) - (0.25f * sinY),
            1.08f,
            (0.85f * sinY) + (0.25f * cosY));

        float slideSpeed = Math.Clamp(w.FlumeDischargeVelocityMps, 1.2f, 5.5f);
        Vector3 slideVel = new Vector3(
            slideSpeed * cosY,
            -slideSpeed * MathF.Sin(w.FlumeSlopeRad),
            slideSpeed * sinY);

        _shards[slot] = new ObsidianSlagShardNode
        {
            SourceWheelId = w.WheelId,
            WorldPosition = spawnPos,
            Velocity = slideVel,
            MassKg = massKg,
            Glow01 = Math.Clamp((w.ReservoirMagmaTempK - 950.0f) / 600.0f, 0.25f, 1.0f),
            FlumeProgress01 = 0.0f,
            AgeSec = 0.0f,
            MaxLifeSec = 1.45f,
            IsActive = 1,
            Reserved0 = 0,
            Reserved1 = 0
        };
    }

    private static void ClassifyOperationalState(ref MagmaSiphonWheelNode w)
    {
        if (w.IsWaterQuenched != 0)
        {
            w.OperationalState = MagmaSiphonWheelMode.FloodQuenched;
        }
        else if (w.BrakeEngaged != 0)
        {
            w.OperationalState = MagmaSiphonWheelMode.BrakeLocked;
        }
        else if (w.SlagChiselPulse01 > 0.35f)
        {
            w.OperationalState = MagmaSiphonWheelMode.SlagShedding;
        }
        else if (w.Discipline == MagmaSiphonDiscipline.HighHeadOverdrive && w.IsSiphoning)
        {
            w.OperationalState = MagmaSiphonWheelMode.OverdriveWeir;
        }
        else if (w.HeatExchangedWatts >= 800.0f)
        {
            w.OperationalState = MagmaSiphonWheelMode.HeatExchanging;
        }
        else if (w.IsSiphoning)
        {
            w.OperationalState = MagmaSiphonWheelMode.SiphonFlowing;
        }
        else
        {
            w.OperationalState = MagmaSiphonWheelMode.SealedIdle;
        }
    }

    private void PublishSnapshot(ulong microTickIndex)
    {
        int activeCount = 0;
        int spinningCount = 0;
        int sheddingCount = 0;
        int quenchedCount = 0;
        uint totalShards = 0u;
        float sumHead = 0.0f;
        float peakHead = 0.0f;
        float sumOmega = 0.0f;
        float totalPower = 0.0f;
        float totalHeat = 0.0f;
        float totalSlagKg = 0.0f;
        float peakSpl = 0.0f;
        int totalVoxels = 0;

        for (int i = 0; i < _wheelCount; i++)
        {
            ref readonly MagmaSiphonWheelNode w = ref _wheels[i];
            if (w.IsActive == 0) continue;

            activeCount++;
            if (w.AngularVelocityRadPerSec >= 0.45f) spinningCount++;
            if (w.SlagChiselPulse01 > 0.25f) sheddingCount++;
            if (w.IsWaterQuenched != 0) quenchedCount++;

            totalShards += w.SlagShardCountShed;
            sumHead += w.ConvectionHeadPressureKPa;
            if (w.ConvectionHeadPressureKPa > peakHead) peakHead = w.ConvectionHeadPressureKPa;
            sumOmega += w.AngularVelocityRadPerSec;
            totalPower += w.ShaftPowerWatts;
            totalHeat += w.HeatExchangedWatts;
            totalSlagKg += w.TotalObsidianSlagShedKg;
            if (w.AcousticHumSplDb > peakSpl) peakSpl = w.AcousticHumSplDb;
            totalVoxels += w.CoupledVoxelsCount;
        }

        int activePlumes = 0;
        for (int p = 0; p < _plumes.Length; p++)
        {
            if (_plumes[p].IsActive != 0) activePlumes++;
        }

        int activeShards = 0;
        for (int s = 0; s < _shards.Length; s++)
        {
            if (_shards[s].IsActive != 0) activeShards++;
        }

        _latestFrame = new MagmaSiphonWheelSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveWheelCount = activeCount,
            SpinningWheelCount = spinningCount,
            SheddingWheelCount = sheddingCount,
            QuenchedWheelCount = quenchedCount,
            ActivePlumeCount = activePlumes,
            ActiveShardCount = activeShards,
            EventCount = _eventCount,
            TotalSlagShardsShed = totalShards,
            MeanHeadPressureKPa = activeCount > 0 ? sumHead / activeCount : 0.0f,
            PeakHeadPressureKPa = peakHead,
            MeanAngularVelocityRadPerSec = activeCount > 0 ? sumOmega / activeCount : 0.0f,
            TotalShaftPowerWatts = totalPower,
            TotalHeatExchangedWatts = totalHeat,
            TotalObsidianSlagShedKg = totalSlagKg,
            PeakAcousticSplDb = peakSpl,
            CoupledVoxelsStepped = totalVoxels
        };

        MagmaSiphonWheelSnapshot target = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        target.CopyFrom(
            in _latestFrame,
            _wheels.AsSpan(0, _wheelCount),
            _plumes,
            _shards,
            _events.AsSpan(0, _eventCount));
        _snapshotBuffer.Publish(target);
    }

    private int FindWheelIndex(uint wheelId)
    {
        for (int i = 0; i < _wheelCount; i++)
        {
            if (_wheels[i].IsActive != 0 && _wheels[i].WheelId == wheelId)
            {
                return i;
            }
        }
        return -1;
    }

    private void EmitEvent(
        ulong microTickIndex,
        uint wheelId,
        Vector3 worldPos,
        float magnitude,
        float angularVelRadPerSec,
        float tempK,
        MagmaSiphonWheelEventKind kind)
    {
        if (_eventCount >= MaxEvents) return;
        _events[_eventCount++] = new MagmaSiphonWheelEvent
        {
            MicroTickIndex = microTickIndex,
            WheelId = wheelId,
            WorldPosition = worldPos,
            Magnitude = magnitude,
            AngularVelocityRadPerSec = angularVelRadPerSec,
            TempK = tempK,
            Kind = kind,
            Reserved = 0
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeMagmaViscosityPaS(float tempK)
    {
        // Basaltic magma viscosity climbs steeply as temperature drops toward 1050 K
        float normalizedCool = Math.Clamp((1550.0f - tempK) / 480.0f, 0.0f, 1.4f);
        return 8.5f * MathF.Exp(1.85f * normalizedCool);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
