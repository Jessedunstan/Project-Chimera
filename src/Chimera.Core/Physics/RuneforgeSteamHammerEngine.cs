using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operating cycle mode for a dwarven boiler-rune steam drop-hammer.
/// </summary>
public enum RuneforgeHammerCycleMode : byte
{
    Standby = 0,
    AutoForging = 1,
    SingleBlow = 2,
    QuenchCycle = 3,
    DampedHold = 4
}

/// <summary>
/// Live thermodynamic, pneumatic, and structural state of a <see cref="RuneforgeHammerNode"/>.
/// </summary>
public enum RuneforgeHammerState : byte
{
    Idle = 0,
    Pressurizing = 1,
    TupRaising = 2,
    DropStrike = 3,
    AnvilRinging = 4,
    QuenchSteaming = 5,
    BoilerOverpressure = 6,
    WaterChoked = 7
}

/// <summary>
/// Subterranean forge ingot alloy resting on the anvil die.
/// </summary>
public enum RuneforgeIngotAlloy : byte
{
    None = 0,
    RunicSteel = 1,
    DwarvenBronze = 2,
    MithrilAlloy = 3,
    StarIron = 4,
    AdamantFolded = 5
}

/// <summary>
/// Piston stroke phase within a single drop-tup steam hammer cycle.
/// </summary>
public enum RuneforgePistonPhase : byte
{
    RestCharge = 0,
    SteamLift = 1,
    TopCutoff = 2,
    DropStroke = 3
}

/// <summary>
/// Discrete physical interaction event emitted by <see cref="RuneforgeSteamHammerEngine"/>.
/// </summary>
public enum RuneforgeHammerEventKind : byte
{
    None = 0,
    TupImpact = 1,
    SlagScaleShed = 2,
    ExhaustPlumeVented = 3,
    QuenchSteamFlash = 4,
    AnvilCavernRing = 5,
    IngotForged = 6,
    BoilerReliefVent = 7
}

/// <summary>
/// Unmanaged 4-byte-packed state for a pressurized boiler-rune steam hammer, drop-tup ram,
/// anvil die, glowing forge ingot, and quench trough. Zero-GC contiguous iteration.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RuneforgeHammerNode
{
    public uint HammerId;
    public Vector3 Position;
    public float FacingYawRad;

    // Pressurized boiler-rune steam cylinder
    public float BoilerRuneHeatWatts;
    public float BoilerWaterKg;
    public float BoilerTempK;
    public float BoilerPressureKPa;
    public float SteamValveOpen01;
    public float CylinderChamberPressureKPa;
    public float ExhaustVentPressureKPa;

    // Drop-tup anvil impact momentum
    public float TupMassKg;
    public float MaxStrokeMeters;
    public float PistonStrokeMeters;
    public float TupVelocityMps;
    public float LastImpactSpeedMps;
    public float LastImpactMomentumKgMps;
    public float LastImpactEnergyJ;
    public uint TotalImpactCount;

    // Glowing ingot cooling & quenched slag scale shedding
    public float IngotMassKg;
    public float IngotTempK;
    public float IngotGlow01;
    public float ForgingProgress01;
    public float ForgingPlasticity01;
    public float OxideScaleMassKg;
    public float TotalSlagScaleShedKg;
    public uint CompletedIngotsCount;
    public float QuenchWaterKg;
    public float QuenchSteamIntensity01;

    // Anvil-shock cavern ringing
    public float AnvilRingAmplitude01;
    public float AnvilRingPhaseRad;
    public float AnvilRingFreqHz;
    public float AnvilSoundPressureLevelDb;
    public float AcousticPowerWatts;
    public float SeismicExcitation01;
    public float AmbientTempK;
    public float DwellTimerSec;
    public int CoupledVoxelsCount;

    public RuneforgeIngotAlloy IngotAlloy;
    public RuneforgeHammerCycleMode CycleMode;
    public RuneforgeHammerState OperationalState;
    public RuneforgePistonPhase PistonPhase;
    public byte IsActive;
    public byte IsAnchoredInStone;
    public byte HasMagmaHearthBelow;
    public byte IsFloodedChoked;
    public byte ImpactPulse;
    public byte QuenchPulse;
    public byte ReliefVentPulse;
    public byte SingleBlowQueued;

    /// <summary>Boiler chamber temperature in Celsius.</summary>
    public readonly float BoilerTempC => SimulationConstants.KelvinToCelsius(BoilerTempK);

    /// <summary>Anvil ingot temperature in Celsius.</summary>
    public readonly float IngotTempC => SimulationConstants.KelvinToCelsius(IngotTempK);

    /// <summary>True when boiler pressure exceeds atmospheric pressure with active steam generation.</summary>
    public readonly bool IsSteaming =>
        IsActive != 0 && BoilerPressureKPa > RuneforgeSteamHammerEngine.AtmosphericPressureKPa + 15.0f;

    /// <summary>True when ingot radiates visible incandescent glow.</summary>
    public readonly bool IsIngotGlowing =>
        IsActive != 0 && IngotAlloy != RuneforgeIngotAlloy.None && IngotGlow01 > 0.03f;
}

/// <summary>
/// Unmanaged rising subterranean forge-exhaust or quench-flash steam plume node.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RuneforgeSteamPlumeNode
{
    public uint SourceHammerId;
    public Vector3 Origin;
    public Vector3 Apex;
    public float RadiusMeters;
    public float UpwardVelocityMps;
    public float SteamDensity01;
    public float HeatIntensity01;
    public float PlumeTempK;
    public float ExhaustPressureKPa;
    public float AgeSec;
    public float MaxLifeSec;
    public byte IsQuenchFlash;
    public byte IsActive;
}

/// <summary>
/// Unmanaged ballistic flake of quenched oxide slag scale shed from a forged ingot.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RuneforgeSlagScaleNode
{
    public uint SourceHammerId;
    public Vector3 Position;
    public Vector3 Velocity;
    public float MassKg;
    public float TempK;
    public float AgeSec;
    public float MaxLifeSec;
    public byte IsQuenched;
    public byte IsActive;
}

/// <summary>
/// Fixed unmanaged telemetry event emitted by <see cref="RuneforgeSteamHammerEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RuneforgeHammerEvent
{
    public ulong MicroTickIndex;
    public uint HammerId;
    public Vector3 WorldPosition;
    public float Magnitude;
    public float FrequencyHz;
    public float TempK;
    public RuneforgeHammerEventKind Kind;
    public byte Reserved;
}

/// <summary>
/// Unmanaged per-tick telemetry summary emitted by <see cref="RuneforgeSteamHammerEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RuneforgeSteamHammerSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveHammerCount;
    public int StrikingHammerCount;
    public int RingingHammerCount;
    public int ActivePlumeCount;
    public int ActiveSlagScaleCount;
    public int EventCount;
    public uint TotalImpactCount;
    public uint TotalCompletedIngots;
    public float MeanBoilerPressureKPa;
    public float PeakBoilerPressureKPa;
    public float MeanIngotTempK;
    public float PeakAnvilSplDb;
    public float TotalSlagScaleShedKg;
    public float TotalAcousticPowerWatts;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated snapshot packet exchanged lock-free through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class RuneforgeSteamHammerSnapshot
{
    public bool Initialized;
    public RuneforgeSteamHammerSnapshotFrame Frame;
    public readonly RuneforgeHammerNode[] Hammers =
        new RuneforgeHammerNode[RuneforgeSteamHammerEngine.MaxHammers];
    public readonly RuneforgeSteamPlumeNode[] Plumes =
        new RuneforgeSteamPlumeNode[RuneforgeSteamHammerEngine.MaxSteamPlumes];
    public readonly RuneforgeSlagScaleNode[] SlagScales =
        new RuneforgeSlagScaleNode[RuneforgeSteamHammerEngine.MaxSlagScales];
    public readonly RuneforgeHammerEvent[] Events =
        new RuneforgeHammerEvent[RuneforgeSteamHammerEngine.MaxEvents];
    public int HammerCount;
    public int PlumeCount;
    public int SlagScaleCount;
    public int EventCount;

    public void CopyFrom(
        in RuneforgeSteamHammerSnapshotFrame frame,
        ReadOnlySpan<RuneforgeHammerNode> sourceHammers,
        ReadOnlySpan<RuneforgeSteamPlumeNode> sourcePlumes,
        ReadOnlySpan<RuneforgeSlagScaleNode> sourceSlags,
        ReadOnlySpan<RuneforgeHammerEvent> sourceEvents)
    {
        Initialized = true;
        Frame = frame;

        int hCount = Math.Min(sourceHammers.Length, Hammers.Length);
        sourceHammers.Slice(0, hCount).CopyTo(Hammers);
        HammerCount = hCount;

        int pCount = Math.Min(sourcePlumes.Length, Plumes.Length);
        sourcePlumes.Slice(0, pCount).CopyTo(Plumes);
        PlumeCount = pCount;

        int sCount = Math.Min(sourceSlags.Length, SlagScales.Length);
        sourceSlags.Slice(0, sCount).CopyTo(SlagScales);
        SlagScaleCount = sCount;

        int eCount = Math.Min(sourceEvents.Length, Events.Length);
        sourceEvents.Slice(0, eCount).CopyTo(Events);
        EventCount = eCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Runeforge Steam Hammer engine.
/// Simulates pressurized boiler-rune steam cylinders, gravity-and-steam drop-tup anvil impact momentum,
/// quenched slag scale shedding, subterranean forge-exhaust steam plumes, anvil-shock cavern ringing,
/// and glowing ingot cooling coupled to <see cref="VoxelWorld"/>, <see cref="DfThermodynamicsEngine"/>,
/// <see cref="UnifiedPotentialField"/>, <see cref="VolumetricAcousticWaveEngine"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class RuneforgeSteamHammerEngine
{
    public const int MaxHammers = 16;
    public const int MaxSteamPlumes = 32;
    public const int MaxSlagScales = 48;
    public const int MaxEvents = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float AmbientCavernTempK = 293.15f;
    public const float WaterBoilingTempK = 373.15f;
    public const float AtmosphericPressureKPa = 101.325f;
    public const float MaxBoilerTempK = 640.0f;
    public const float MaxBoilerPressureKPa = 1280.0f;
    public const float ReliefValvePressureKPa = 1120.0f;
    public const float MinOperatingPressureKPa = 185.0f;

    public const float DefaultTupMassKg = 420.0f;
    public const float MinTupMassKg = 140.0f;
    public const float MaxTupMassKg = 1200.0f;
    public const float DefaultStrokeMeters = 1.15f;
    public const float DefaultBoilerRuneHeatWatts = 34000.0f;
    public const float MaxBoilerWaterKg = 140.0f;
    public const float MaxIngotTempK = 1650.0f;
    public const float VisibleGlowStartTempK = 790.0f;
    public const float WhiteHeatTempK = 1480.0f;

    private const float GravityMps2 = 9.81f;
    private const float PistonEffectiveAreaM2 = 0.042f;
    private const float SteamLatentHeatJPerKg = 2.257e6f;
    private const float StefanBoltzmannCoeff = 5.670374e-8f;
    private const float AcousticReferencePowerWatts = 1.0e-12f;
    private const float BaseAnvilRingFreqHz = 348.0f;
    private const byte FluxSourcePillarId = 25;

    private readonly RuneforgeHammerNode[] _hammers = new RuneforgeHammerNode[MaxHammers];
    private readonly RuneforgeSteamPlumeNode[] _plumes = new RuneforgeSteamPlumeNode[MaxSteamPlumes];
    private readonly RuneforgeSlagScaleNode[] _slagScales = new RuneforgeSlagScaleNode[MaxSlagScales];
    private readonly RuneforgeHammerEvent[] _events = new RuneforgeHammerEvent[MaxEvents];

    private int _hammerCount;
    private int _plumeCursor;
    private int _slagCursor;
    private int _eventCount;
    private uint _nextHammerId = 1u;
    private RuneforgeSteamHammerSnapshotFrame _latestFrame;

    private readonly RuneforgeSteamHammerSnapshot _backBufferA = new();
    private readonly RuneforgeSteamHammerSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<RuneforgeSteamHammerSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private DfThermodynamicsEngine? _dfThermo;
    private VolumetricAcousticWaveEngine? _acousticEngine;
    private Vector3 _thermoGridAnchorWorld;
    private Vector3 _acousticGridAnchorWorld;

    public RuneforgeSteamHammerEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<RuneforgeSteamHammerSnapshot>(_backBufferA);
    }

    public int HammerCount => _hammerCount;
    public int EventCount => _eventCount;
    public Vector3 ThermoGridAnchorWorld => _thermoGridAnchorWorld;
    public Vector3 AcousticGridAnchorWorld => _acousticGridAnchorWorld;
    public ref readonly RuneforgeSteamHammerSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<RuneforgeHammerNode> Hammers => _hammers.AsSpan(0, _hammerCount);
    public ReadOnlySpan<RuneforgeSteamPlumeNode> Plumes => _plumes;
    public ReadOnlySpan<RuneforgeSlagScaleNode> SlagScales => _slagScales;
    public ReadOnlySpan<RuneforgeHammerEvent> RecentEvents => _events.AsSpan(0, _eventCount);
    public DoubleBufferedSnapshot<RuneforgeSteamHammerSnapshot> SnapshotBuffer => _snapshotBuffer;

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

    public void AttachAcousticEngine(VolumetricAcousticWaveEngine? acousticEngine, Vector3 gridAnchorWorld = default)
    {
        _acousticEngine = acousticEngine;
        if (IsFiniteVector(gridAnchorWorld))
        {
            _acousticGridAnchorWorld = gridAnchorWorld;
        }
    }

    public void SetThermoGridAnchor(Vector3 gridAnchorWorld)
    {
        if (IsFiniteVector(gridAnchorWorld))
        {
            _thermoGridAnchorWorld = gridAnchorWorld;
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
        Array.Clear(_hammers, 0, _hammers.Length);
        Array.Clear(_plumes, 0, _plumes.Length);
        Array.Clear(_slagScales, 0, _slagScales.Length);
        Array.Clear(_events, 0, _events.Length);

        _hammerCount = 0;
        _plumeCursor = 0;
        _slagCursor = 0;
        _eventCount = 0;
        _nextHammerId = 1u;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<RuneforgeHammerNode>.Empty,
            ReadOnlySpan<RuneforgeSteamPlumeNode>.Empty,
            ReadOnlySpan<RuneforgeSlagScaleNode>.Empty,
            ReadOnlySpan<RuneforgeHammerEvent>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<RuneforgeHammerNode>.Empty,
            ReadOnlySpan<RuneforgeSteamPlumeNode>.Empty,
            ReadOnlySpan<RuneforgeSlagScaleNode>.Empty,
            ReadOnlySpan<RuneforgeHammerEvent>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterHammer(
        Vector3 position,
        float facingYawRad = 0.0f,
        float tupMassKg = DefaultTupMassKg,
        float boilerRuneHeatWatts = DefaultBoilerRuneHeatWatts,
        float initialBoilerTempK = 435.0f,
        float initialBoilerWaterKg = 88.0f,
        float steamValveOpen01 = 0.78f,
        RuneforgeIngotAlloy ingotAlloy = RuneforgeIngotAlloy.RunicSteel,
        float initialIngotTempK = 1280.0f,
        RuneforgeHammerCycleMode cycleMode = RuneforgeHammerCycleMode.AutoForging)
    {
        if (!IsFiniteVector(position) || _hammerCount >= MaxHammers)
        {
            return 0u;
        }

        float clampedTup = Math.Clamp(float.IsFinite(tupMassKg) ? tupMassKg : DefaultTupMassKg, MinTupMassKg, MaxTupMassKg);
        float clampedHeat = Math.Clamp(float.IsFinite(boilerRuneHeatWatts) ? boilerRuneHeatWatts : DefaultBoilerRuneHeatWatts, 0.0f, 120000.0f);
        float clampedBoilerK = Math.Clamp(float.IsFinite(initialBoilerTempK) ? initialBoilerTempK : 435.0f, AmbientCavernTempK, MaxBoilerTempK);
        float clampedWater = Math.Clamp(float.IsFinite(initialBoilerWaterKg) ? initialBoilerWaterKg : 88.0f, 0.0f, MaxBoilerWaterKg);
        float clampedValve = Math.Clamp(float.IsFinite(steamValveOpen01) ? steamValveOpen01 : 0.78f, 0.0f, 1.0f);
        float clampedIngotK = Math.Clamp(float.IsFinite(initialIngotTempK) ? initialIngotTempK : 1280.0f, AmbientCavernTempK, MaxIngotTempK);

        float initialPressureKPa = ComputeSteamPressureKPa(clampedBoilerK, clampedWater);
        float initialGlow01 = ComputeIngotGlow01(clampedIngotK);

        uint id = _nextHammerId++;
        int idx = _hammerCount++;
        _hammers[idx] = new RuneforgeHammerNode
        {
            HammerId = id,
            Position = position,
            FacingYawRad = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f,
            BoilerRuneHeatWatts = clampedHeat,
            BoilerWaterKg = clampedWater,
            BoilerTempK = clampedBoilerK,
            BoilerPressureKPa = initialPressureKPa,
            SteamValveOpen01 = clampedValve,
            CylinderChamberPressureKPa = AtmosphericPressureKPa,
            ExhaustVentPressureKPa = 0.0f,
            TupMassKg = clampedTup,
            MaxStrokeMeters = DefaultStrokeMeters,
            PistonStrokeMeters = cycleMode == RuneforgeHammerCycleMode.AutoForging ? 0.35f : 0.0f,
            TupVelocityMps = 0.0f,
            LastImpactSpeedMps = 0.0f,
            LastImpactMomentumKgMps = 0.0f,
            LastImpactEnergyJ = 0.0f,
            TotalImpactCount = 0u,
            IngotMassKg = ingotAlloy != RuneforgeIngotAlloy.None ? 14.0f : 0.0f,
            IngotTempK = ingotAlloy != RuneforgeIngotAlloy.None ? clampedIngotK : AmbientCavernTempK,
            IngotGlow01 = ingotAlloy != RuneforgeIngotAlloy.None ? initialGlow01 : 0.0f,
            ForgingProgress01 = 0.0f,
            ForgingPlasticity01 = ingotAlloy != RuneforgeIngotAlloy.None ? ComputeAlloyPlasticity01(ingotAlloy, clampedIngotK) : 0.0f,
            OxideScaleMassKg = ingotAlloy != RuneforgeIngotAlloy.None ? 0.24f : 0.0f,
            TotalSlagScaleShedKg = 0.0f,
            CompletedIngotsCount = 0u,
            QuenchWaterKg = 45.0f,
            QuenchSteamIntensity01 = 0.0f,
            AnvilRingAmplitude01 = 0.0f,
            AnvilRingPhaseRad = 0.0f,
            AnvilRingFreqHz = ComputeAnvilRingFreqHz(clampedTup),
            AnvilSoundPressureLevelDb = 0.0f,
            AcousticPowerWatts = 0.0f,
            SeismicExcitation01 = 0.0f,
            AmbientTempK = AmbientCavernTempK,
            DwellTimerSec = 0.0f,
            CoupledVoxelsCount = 0,
            IngotAlloy = ingotAlloy,
            CycleMode = cycleMode,
            OperationalState = RuneforgeHammerState.Pressurizing,
            PistonPhase = RuneforgePistonPhase.RestCharge,
            IsActive = 1,
            IsAnchoredInStone = 1,
            HasMagmaHearthBelow = 0,
            IsFloodedChoked = 0,
            ImpactPulse = 0,
            QuenchPulse = 0,
            ReliefVentPulse = 0,
            SingleBlowQueued = 0
        };

        return id;
    }

    public bool StrikeSingleBlow(uint hammerId, float valveBoost01 = 1.0f)
    {
        int idx = FindHammerIndex(hammerId);
        if (idx < 0) return false;

        ref RuneforgeHammerNode h = ref _hammers[idx];
        h.SteamValveOpen01 = Math.Clamp(float.IsFinite(valveBoost01) ? valveBoost01 : 1.0f, 0.25f, 1.0f);
        h.SingleBlowQueued = 1;
        if (h.CycleMode == RuneforgeHammerCycleMode.Standby || h.CycleMode == RuneforgeHammerCycleMode.DampedHold)
        {
            h.CycleMode = RuneforgeHammerCycleMode.SingleBlow;
        }
        return true;
    }

    public bool SetCycleMode(uint hammerId, RuneforgeHammerCycleMode mode)
    {
        int idx = FindHammerIndex(hammerId);
        if (idx < 0) return false;

        ref RuneforgeHammerNode h = ref _hammers[idx];
        h.CycleMode = mode;
        if (mode == RuneforgeHammerCycleMode.SingleBlow)
        {
            h.SingleBlowQueued = 1;
        }
        return true;
    }

    public bool SetSteamValve(uint hammerId, float open01)
    {
        int idx = FindHammerIndex(hammerId);
        if (idx < 0) return false;

        _hammers[idx].SteamValveOpen01 = Math.Clamp(float.IsFinite(open01) ? open01 : 0.75f, 0.0f, 1.0f);
        return true;
    }

    public bool StokeBoilerRune(uint hammerId, float boilerHeatWatts, float addWaterKg = 0.0f)
    {
        int idx = FindHammerIndex(hammerId);
        if (idx < 0) return false;

        ref RuneforgeHammerNode h = ref _hammers[idx];
        if (float.IsFinite(boilerHeatWatts) && boilerHeatWatts >= 0.0f)
        {
            h.BoilerRuneHeatWatts = Math.Clamp(boilerHeatWatts, 0.0f, 120000.0f);
        }
        if (float.IsFinite(addWaterKg) && addWaterKg > 0.0f)
        {
            h.BoilerWaterKg = Math.Clamp(h.BoilerWaterKg + addWaterKg, 0.0f, MaxBoilerWaterKg);
        }
        return true;
    }

    public bool LoadIngot(uint hammerId, RuneforgeIngotAlloy alloy, float ingotTempK = 1320.0f, float massKg = 14.0f)
    {
        int idx = FindHammerIndex(hammerId);
        if (idx < 0) return false;

        ref RuneforgeHammerNode h = ref _hammers[idx];
        h.IngotAlloy = alloy;
        if (alloy == RuneforgeIngotAlloy.None)
        {
            h.IngotMassKg = 0.0f;
            h.IngotTempK = h.AmbientTempK;
            h.IngotGlow01 = 0.0f;
            h.ForgingProgress01 = 0.0f;
            h.OxideScaleMassKg = 0.0f;
            return true;
        }

        h.IngotMassKg = Math.Clamp(float.IsFinite(massKg) ? massKg : 14.0f, 2.0f, 45.0f);
        h.IngotTempK = Math.Clamp(float.IsFinite(ingotTempK) ? ingotTempK : 1320.0f, h.AmbientTempK, MaxIngotTempK);
        h.IngotGlow01 = ComputeIngotGlow01(h.IngotTempK);
        h.ForgingProgress01 = 0.0f;
        h.ForgingPlasticity01 = ComputeAlloyPlasticity01(alloy, h.IngotTempK);
        h.OxideScaleMassKg = Math.Clamp(h.OxideScaleMassKg + 0.18f, 0.0f, 2.5f);
        return true;
    }

    public bool TriggerWaterQuench(uint hammerId, float quenchSplashKg = 10.0f)
    {
        int idx = FindHammerIndex(hammerId);
        if (idx < 0) return false;

        ref RuneforgeHammerNode h = ref _hammers[idx];
        float splash = Math.Clamp(float.IsFinite(quenchSplashKg) ? quenchSplashKg : 10.0f, 1.0f, 35.0f);
        h.QuenchWaterKg = Math.Clamp(h.QuenchWaterKg + (splash * 0.4f), 0.0f, 90.0f);
        h.QuenchPulse = 1;
        h.QuenchSteamIntensity01 = Math.Clamp(MathF.Max(h.QuenchSteamIntensity01, 0.85f), 0.0f, 1.0f);
        return true;
    }

    /// <summary>
    /// Advances all runeforge steam hammers, plumes, and shed slag scales by exactly one 60 Hz tick (0-byte GC).
    /// </summary>
    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld = null,
        UnifiedPotentialField? unifiedField = null,
        DfThermodynamicsEngine? dfThermo = null,
        VolumetricAcousticWaveEngine? acousticEngine = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;
        dfThermo ??= _dfThermo;
        acousticEngine ??= _acousticEngine;

        _eventCount = 0;

        StepActivePlumes(FixedDeltaTime);
        StepActiveSlagScales(FixedDeltaTime);

        Span<RuneforgeHammerNode> hammers = _hammers.AsSpan(0, _hammerCount);
        for (int i = 0; i < hammers.Length; i++)
        {
            ref RuneforgeHammerNode h = ref hammers[i];
            if (h.IsActive == 0) continue;

            h.CoupledVoxelsCount = 0;
            h.ImpactPulse = 0;
            h.ReliefVentPulse = 0;

            bool externalQuenchRequested = h.QuenchPulse != 0;
            h.QuenchPulse = 0;

            int bx = (int)MathF.Floor(h.Position.X);
            int by = (int)MathF.Floor(h.Position.Y);
            int bz = (int)MathF.Floor(h.Position.Z);

            // 1. Sample VoxelWorld foundation, magma hearth proximity, and floodwater contact
            float ambientTempSumK = 0.0f;
            float ambientTempCount = 0.0f;
            bool anchoredInStone = voxelWorld == null;
            bool magmaHearthBelow = false;
            bool chamberFlooded = false;
            float seismicInput = 0.0f;

            if (voxelWorld != null)
            {
                Voxel baseVoxel = voxelWorld.GetVoxel(bx, by - 1, bz);
                h.CoupledVoxelsCount++;
                if (baseVoxel.IsSolid)
                {
                    MaterialCategory cat = MaterialRegistry.GetProperties(baseVoxel.Material).Category;
                    anchoredInStone =
                        cat == MaterialCategory.IgneousExtrusiveRock ||
                        cat == MaterialCategory.IgneousIntrusiveRock ||
                        cat == MaterialCategory.MetamorphicRock ||
                        cat == MaterialCategory.SedimentaryRock ||
                        cat == MaterialCategory.Metal;
                }

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        Voxel sub = voxelWorld.GetVoxel(bx + dx, by - 1, bz + dz);
                        h.CoupledVoxelsCount++;
                        if (sub.Material == MaterialId.LiquidMagma || sub.TemperatureK >= 950)
                        {
                            magmaHearthBelow = true;
                        }
                        if (sub.TemperatureK > 0)
                        {
                            ambientTempSumK += Math.Clamp((float)sub.TemperatureK, 240.0f, 1200.0f);
                            ambientTempCount += 1.0f;
                        }

                        Voxel floorV = voxelWorld.GetVoxel(bx + dx, by, bz + dz);
                        h.CoupledVoxelsCount++;
                        if (floorV.IsFluid && floorV.FluidDepth1To7 >= 4 && floorV.Material == MaterialId.LiquidWater)
                        {
                            chamberFlooded = true;
                        }
                    }
                }
            }

            // 2. Sample UnifiedPotentialField & DfThermodynamicsEngine & CausalFluxBus
            if (unifiedField != null && unifiedField.TryGetCell(bx, by, bz, out UnifiedCellState uCell))
            {
                h.CoupledVoxelsCount++;
                if (float.IsFinite(uCell.TemperatureKelvin))
                {
                    ambientTempSumK += Math.Clamp(uCell.TemperatureKelvin, 240.0f, 1200.0f);
                    ambientTempCount += 1.0f;
                }
                if (float.IsFinite(uCell.WaterMassKg) && uCell.WaterMassKg > 550.0f)
                {
                    chamberFlooded = true;
                }
                if (float.IsFinite(uCell.SeismicWaveAmplitude))
                {
                    seismicInput += MathF.Abs(uCell.SeismicWaveAmplitude);
                }
            }

            if (dfThermo != null)
            {
                int lx = Math.Clamp((int)MathF.Floor(h.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2), 0, dfThermo.SizeX - 1);
                int ly = Math.Clamp((int)MathF.Floor(h.Position.Y - _thermoGridAnchorWorld.Y) + 1, 0, dfThermo.SizeY - 1);
                int lz = Math.Clamp((int)MathF.Floor(h.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2), 0, dfThermo.SizeZ - 1);
                if (dfThermo.InBounds(lx, ly, lz))
                {
                    ref readonly DfThermalCell tCell = ref dfThermo.GetCell(lx, ly, lz);
                    float tK = Math.Clamp(UnifiedCellState.UristToKelvin(tCell.TemperatureUrist), 240.0f, 1400.0f);
                    ambientTempSumK += tK;
                    ambientTempCount += 1.0f;
                }
            }

            if (fluxBus != null)
            {
                float thermalFlux = fluxBus.Sample(h.Position, CausalFluxKind.Thermal, microTickIndex);
                float seismicFlux = fluxBus.Sample(h.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    ambientTempSumK += Math.Clamp(AmbientCavernTempK + (thermalFlux * 32.0f), 240.0f, 1200.0f);
                    ambientTempCount += 1.0f;
                }
                if (float.IsFinite(seismicFlux) && seismicFlux > 0.0f)
                {
                    seismicInput += seismicFlux * 0.25f;
                }
            }

            float targetAmbientK = ambientTempCount > 0.0f
                ? Math.Clamp(ambientTempSumK / ambientTempCount, 240.0f, 950.0f)
                : AmbientCavernTempK;
            h.AmbientTempK += (targetAmbientK - h.AmbientTempK) * 0.08f;
            h.IsAnchoredInStone = anchoredInStone ? (byte)1 : (byte)0;
            h.HasMagmaHearthBelow = magmaHearthBelow ? (byte)1 : (byte)0;
            h.IsFloodedChoked = chamberFlooded ? (byte)1 : (byte)0;
            h.SeismicExcitation01 += (Math.Clamp(seismicInput * 0.35f, 0.0f, 1.0f) - h.SeismicExcitation01) * 0.20f;

            // 3. Pressurized Boiler-Rune Steam Cylinder Thermodynamics
            float magmaBonusW = magmaHearthBelow ? 16000.0f : 0.0f;
            float activeHeaterW = h.CycleMode == RuneforgeHammerCycleMode.DampedHold
                ? h.BoilerRuneHeatWatts * 0.15f
                : h.BoilerRuneHeatWatts;
            float floodDrainW = chamberFlooded ? 22000.0f : 0.0f;

            float boilerThermalCapJPerK = 42000.0f + (h.BoilerWaterKg * 4184.0f);
            float boilerHeatLossW = (h.BoilerTempK - h.AmbientTempK) * 48.0f + floodDrainW;
            float boilerNetW = activeHeaterW + magmaBonusW - boilerHeatLossW;

            float steamMassConsumedKgPerSec = 0.0f;
            if (h.BoilerTempK > WaterBoilingTempK && h.BoilerWaterKg > 0.05f && h.PistonPhase == RuneforgePistonPhase.SteamLift)
            {
                steamMassConsumedKgPerSec = 0.045f * h.SteamValveOpen01 * Math.Clamp((h.BoilerPressureKPa - AtmosphericPressureKPa) / 500.0f, 0.1f, 2.0f);
            }

            float boilLatentCoolingW = steamMassConsumedKgPerSec * SteamLatentHeatJPerKg * 0.22f;
            float dBoilerK = ((boilerNetW - boilLatentCoolingW) * FixedDeltaTime) / MathF.Max(12000.0f, boilerThermalCapJPerK);
            h.BoilerTempK = Math.Clamp(h.BoilerTempK + dBoilerK, 240.0f, MaxBoilerTempK);
            h.BoilerWaterKg = MathF.Max(0.0f, h.BoilerWaterKg - (steamMassConsumedKgPerSec * FixedDeltaTime));

            // Replenish trace condensed condensate from cavern groundwater so boilers do not dry-lock silently unless run completely dry
            if (h.BoilerWaterKg < 20.0f && h.BoilerWaterKg > 0.01f)
            {
                h.BoilerWaterKg = Math.Clamp(h.BoilerWaterKg + (0.015f * FixedDeltaTime), 0.0f, MaxBoilerWaterKg);
            }

            h.BoilerPressureKPa = ComputeSteamPressureKPa(h.BoilerTempK, h.BoilerWaterKg);

            // Overpressure boiler safety relief valve vents plume cleanly
            if (h.BoilerPressureKPa >= ReliefValvePressureKPa)
            {
                float reliefDeltaKPa = h.BoilerPressureKPa - ReliefValvePressureKPa;
                h.BoilerTempK = MathF.Max(WaterBoilingTempK + 20.0f, h.BoilerTempK - (reliefDeltaKPa * 0.035f));
                h.BoilerPressureKPa = ComputeSteamPressureKPa(h.BoilerTempK, h.BoilerWaterKg);
                h.ExhaustVentPressureKPa = MathF.Max(h.ExhaustVentPressureKPa, reliefDeltaKPa + 140.0f);
                h.ReliefVentPulse = 1;

                if ((microTickIndex % 12UL) == 0UL)
                {
                    Vector3 reliefOrigin = h.Position + new Vector3(-0.75f, 3.05f, -0.35f);
                    SpawnSteamPlume(h.HammerId, reliefOrigin, 2.2f, 0.92f, 0.78f, h.BoilerTempK, h.BoilerPressureKPa, isQuenchFlash: false);
                    EmitEvent(microTickIndex, h.HammerId, reliefOrigin, 0.90f, h.AnvilRingFreqHz, h.BoilerTempK, RuneforgeHammerEventKind.BoilerReliefVent);
                }
            }

            // 4. Drop-Tup Steam Piston Kinematics & Anvil Impact Momentum
            StepDropTupKinematics(ref h, microTickIndex, voxelWorld, unifiedField, acousticEngine, fluxBus);

            // 5. Glowing Ingot Thermal Cooling, Plasticity & Quenched Slag Scale Shedding
            StepIngotAndQuenchScale(ref h, microTickIndex, externalQuenchRequested, unifiedField, dfThermo, fluxBus);

            // 6. Anvil-Shock Cavern Ringing Decay
            StepAnvilCavernRinging(ref h, microTickIndex, acousticEngine);

            // 7. Push boiler exhaust / thermal coupling into DfThermodynamicsEngine & CausalFluxBus
            if (dfThermo != null && (microTickIndex % 4UL) == 0UL)
            {
                int lx = Math.Clamp((int)MathF.Floor(h.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2), 0, dfThermo.SizeX - 1);
                int ly = Math.Clamp((int)MathF.Floor(h.Position.Y - _thermoGridAnchorWorld.Y) + 1, 0, dfThermo.SizeY - 1);
                int lz = Math.Clamp((int)MathF.Floor(h.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2), 0, dfThermo.SizeZ - 1);
                if (dfThermo.InBounds(lx, ly, lz))
                {
                    ref DfThermalCell tCell = ref dfThermo.GetCell(lx, ly, lz);
                    float forgeHotK = MathF.Max(h.BoilerTempK, h.IngotAlloy != RuneforgeIngotAlloy.None ? h.IngotTempK * 0.65f : h.AmbientTempK);
                    float targetLocalK = Math.Clamp(h.AmbientTempK + ((forgeHotK - h.AmbientTempK) * 0.35f), 240.0f, 1250.0f);
                    float targetUrist = UnifiedCellState.KelvinToUrist(targetLocalK);
                    tCell.TemperatureUrist += (targetUrist - tCell.TemperatureUrist) * 0.18f;
                }
            }

            if (fluxBus != null && (microTickIndex % 15UL) == 0UL && (h.IsSteaming || h.IsIngotGlowing))
            {
                float thermalMag = Math.Clamp(((h.BoilerTempK - AmbientCavernTempK) * 0.008f) + (h.IngotGlow01 * 2.4f), 0.2f, 10.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    h.Position + new Vector3(0.0f, 2.2f, 0.0f),
                    thermalMag,
                    14.0f,
                    microTickIndex,
                    CausalFluxKind.Thermal,
                    FluxSourcePillarId));
            }

            // 8. Classify operational state
            ClassifyOperationalState(ref h);
        }

        // 9. Aggregate telemetry frame & publish DoubleBufferedSnapshot
        PublishSnapshot(microTickIndex);
    }

    public void CaptureSnapshot(RuneforgeSteamHammerSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _hammers.AsSpan(0, _hammerCount),
            _plumes,
            _slagScales,
            _events.AsSpan(0, _eventCount));
    }

    private void StepDropTupKinematics(
        ref RuneforgeHammerNode h,
        ulong microTickIndex,
        VoxelWorld? voxelWorld,
        UnifiedPotentialField? unifiedField,
        VolumetricAcousticWaveEngine? acousticEngine,
        CausalFluxBus? fluxBus)
    {
        bool canStroke = h.IsFloodedChoked == 0 &&
                         h.BoilerPressureKPa >= MinOperatingPressureKPa &&
                         h.SteamValveOpen01 > 0.08f;

        if (h.ExhaustVentPressureKPa > 0.0f)
        {
            h.ExhaustVentPressureKPa = MathF.Max(0.0f, h.ExhaustVentPressureKPa - (240.0f * FixedDeltaTime));
        }

        if (h.CycleMode == RuneforgeHammerCycleMode.DampedHold)
        {
            h.PistonPhase = RuneforgePistonPhase.RestCharge;
            h.CylinderChamberPressureKPa = AtmosphericPressureKPa;
            h.TupVelocityMps = 0.0f;
            h.PistonStrokeMeters = MathF.Max(0.0f, h.PistonStrokeMeters - (0.35f * FixedDeltaTime));
            return;
        }

        switch (h.PistonPhase)
        {
            case RuneforgePistonPhase.RestCharge:
            {
                h.CylinderChamberPressureKPa = AtmosphericPressureKPa;
                bool shouldStartLift =
                    (h.CycleMode == RuneforgeHammerCycleMode.AutoForging && canStroke) ||
                    (h.CycleMode == RuneforgeHammerCycleMode.QuenchCycle && canStroke) ||
                    (h.SingleBlowQueued != 0 && canStroke);

                if (shouldStartLift)
                {
                    h.DwellTimerSec += FixedDeltaTime;
                    if (h.DwellTimerSec >= 0.22f || h.SingleBlowQueued != 0)
                    {
                        h.DwellTimerSec = 0.0f;
                        h.SingleBlowQueued = 0;
                        h.PistonPhase = RuneforgePistonPhase.SteamLift;
                    }
                }
                else
                {
                    h.DwellTimerSec = 0.0f;
                }
                break;
            }

            case RuneforgePistonPhase.SteamLift:
            {
                if (!canStroke)
                {
                    // Loss of steam drops tup back down safely
                    h.PistonPhase = RuneforgePistonPhase.DropStroke;
                    break;
                }

                float admissionPressure = AtmosphericPressureKPa +
                    ((h.BoilerPressureKPa - AtmosphericPressureKPa) * h.SteamValveOpen01 * 0.85f);
                h.CylinderChamberPressureKPa = admissionPressure;

                float steamForceN = (admissionPressure - AtmosphericPressureKPa) * 1000.0f * PistonEffectiveAreaM2;
                float gravityForceN = h.TupMassKg * GravityMps2;
                float netAccel = (steamForceN - gravityForceN) / MathF.Max(80.0f, h.TupMassKg);
                // Ensure responsive dwarven hydraulic-steam lift even with heavy tups when pressurized above threshold
                netAccel = MathF.Max(netAccel, 3.2f * h.SteamValveOpen01);

                h.TupVelocityMps = Math.Clamp(h.TupVelocityMps + (netAccel * FixedDeltaTime), -1.0f, 3.8f);
                h.PistonStrokeMeters += h.TupVelocityMps * FixedDeltaTime;

                if (h.PistonStrokeMeters >= h.MaxStrokeMeters)
                {
                    h.PistonStrokeMeters = h.MaxStrokeMeters;
                    h.TupVelocityMps = 0.0f;
                    h.DwellTimerSec = 0.0f;
                    h.PistonPhase = RuneforgePistonPhase.TopCutoff;

                    // Exhaust lower cylinder charge as a crisp subterranean steam plume
                    h.ExhaustVentPressureKPa = admissionPressure - AtmosphericPressureKPa;
                    Vector3 exhaustPos = h.Position + new Vector3(0.72f, 2.75f, -0.22f);
                    SpawnSteamPlume(
                        h.HammerId,
                        exhaustPos,
                        1.85f + (0.9f * h.SteamValveOpen01),
                        0.68f + (0.28f * h.SteamValveOpen01),
                        0.55f,
                        MathF.Max(WaterBoilingTempK, h.BoilerTempK * 0.88f),
                        admissionPressure,
                        isQuenchFlash: false);
                    EmitEvent(microTickIndex, h.HammerId, exhaustPos, h.SteamValveOpen01, h.AnvilRingFreqHz, h.BoilerTempK, RuneforgeHammerEventKind.ExhaustPlumeVented);
                }
                break;
            }

            case RuneforgePistonPhase.TopCutoff:
            {
                h.CylinderChamberPressureKPa = AtmosphericPressureKPa;
                h.DwellTimerSec += FixedDeltaTime;
                if (h.DwellTimerSec >= 0.08f)
                {
                    h.DwellTimerSec = 0.0f;
                    h.TupVelocityMps = -0.35f;
                    h.PistonPhase = RuneforgePistonPhase.DropStroke;
                }
                break;
            }

            case RuneforgePistonPhase.DropStroke:
            {
                // Double-acting top-head steam cushion boosts downward acceleration proportional to valve opening
                float topSteamBoostMps2 = canStroke
                    ? Math.Clamp(((h.BoilerPressureKPa - AtmosphericPressureKPa) / 900.0f) * 14.5f * h.SteamValveOpen01, 0.0f, 16.0f)
                    : 0.0f;
                float downwardAccel = GravityMps2 + topSteamBoostMps2;

                h.TupVelocityMps = Math.Clamp(h.TupVelocityMps - (downwardAccel * FixedDeltaTime), -18.0f, 0.0f);
                h.PistonStrokeMeters += h.TupVelocityMps * FixedDeltaTime;

                if (h.PistonStrokeMeters <= 0.0f)
                {
                    float impactSpeed = MathF.Abs(h.TupVelocityMps);
                    h.PistonStrokeMeters = 0.0f;
                    h.TupVelocityMps = 0.0f;
                    h.PistonPhase = RuneforgePistonPhase.RestCharge;
                    h.DwellTimerSec = 0.0f;

                    if (h.CycleMode == RuneforgeHammerCycleMode.SingleBlow)
                    {
                        h.CycleMode = RuneforgeHammerCycleMode.Standby;
                    }

                    ResolveAnvilTupImpact(ref h, impactSpeed, microTickIndex, voxelWorld, unifiedField, acousticEngine, fluxBus);
                }
                break;
            }
        }
    }

    private void ResolveAnvilTupImpact(
        ref RuneforgeHammerNode h,
        float impactSpeedMps,
        ulong microTickIndex,
        VoxelWorld? voxelWorld,
        UnifiedPotentialField? unifiedField,
        VolumetricAcousticWaveEngine? acousticEngine,
        CausalFluxBus? fluxBus)
    {
        float speed = Math.Clamp(impactSpeedMps, 1.5f, 18.0f);
        float momentumKgMps = h.TupMassKg * speed;
        float energyJ = 0.5f * h.TupMassKg * speed * speed;

        h.LastImpactSpeedMps = speed;
        h.LastImpactMomentumKgMps = momentumKgMps;
        h.LastImpactEnergyJ = energyJ;
        h.TotalImpactCount++;
        h.ImpactPulse = 1;

        Vector3 anvilDiePos = h.Position + new Vector3(0.0f, 1.05f, 0.0f);

        // Plastic deformation work + adiabatic plastic heating + oxide scale spalling
        if (h.IngotAlloy != RuneforgeIngotAlloy.None && h.IngotMassKg > 0.1f)
        {
            float plasticity = ComputeAlloyPlasticity01(h.IngotAlloy, h.IngotTempK);
            h.ForgingPlasticity01 = plasticity;

            float workFraction = 0.38f + (0.44f * plasticity);
            float plasticHeatJ = energyJ * workFraction;
            float ingotSpecificHeat = GetAlloySpecificHeatJPerKgK(h.IngotAlloy);
            float deltaTempK = plasticHeatJ / MathF.Max(1500.0f, h.IngotMassKg * ingotSpecificHeat);
            h.IngotTempK = Math.Clamp(h.IngotTempK + deltaTempK, h.AmbientTempK, MaxIngotTempK);

            float progressStep = Math.Clamp((energyJ / 38000.0f) * (0.30f + (0.85f * plasticity)), 0.02f, 0.38f);
            h.ForgingProgress01 = Math.Clamp(h.ForgingProgress01 + progressStep, 0.0f, 1.0f);

            // Impact spalls brittle oxide slag scale off the ingot surface
            float scaleShed = MathF.Min(h.OxideScaleMassKg, Math.Clamp(0.04f + (energyJ / 90000.0f), 0.03f, 0.28f));
            if (scaleShed > 0.01f)
            {
                h.OxideScaleMassKg = MathF.Max(0.0f, h.OxideScaleMassKg - scaleShed);
                h.TotalSlagScaleShedKg += scaleShed;
                SpawnSlagScaleBurst(h.HammerId, anvilDiePos, scaleShed, h.IngotTempK, isQuenched: false, microTickIndex);
                EmitEvent(microTickIndex, h.HammerId, anvilDiePos, scaleShed, h.AnvilRingFreqHz, h.IngotTempK, RuneforgeHammerEventKind.SlagScaleShed);
            }

            if (h.ForgingProgress01 >= 0.999f)
            {
                h.CompletedIngotsCount++;
                h.ForgingProgress01 = 0.0f;
                // Cycle in a fresh glowing billet automatically when in continuous forging modes so the forge stays productive
                if (h.CycleMode == RuneforgeHammerCycleMode.AutoForging || h.CycleMode == RuneforgeHammerCycleMode.QuenchCycle)
                {
                    h.IngotTempK = 1340.0f;
                    h.OxideScaleMassKg = 0.26f;
                }
                EmitEvent(microTickIndex, h.HammerId, anvilDiePos, 1.0f, h.AnvilRingFreqHz, h.IngotTempK, RuneforgeHammerEventKind.IngotForged);
            }

            if (h.CycleMode == RuneforgeHammerCycleMode.QuenchCycle && h.QuenchWaterKg >= 4.0f && h.IngotTempK >= 620.0f)
            {
                h.QuenchPulse = 1;
                h.QuenchSteamIntensity01 = 1.0f;
            }
        }

        // Anvil-shock cavern ringing excitation
        float ringGain = Math.Clamp((momentumKgMps / 4200.0f) * (h.IsAnchoredInStone != 0 ? 1.0f : 0.72f), 0.22f, 1.0f);
        h.AnvilRingAmplitude01 = Math.Clamp(MathF.Max(h.AnvilRingAmplitude01, ringGain), 0.0f, 1.0f);
        h.AnvilRingFreqHz = ComputeAnvilRingFreqHz(h.TupMassKg) * (1.0f - (0.04f * h.ForgingProgress01));

        float ampSq = h.AnvilRingAmplitude01 * h.AnvilRingAmplitude01;
        h.AcousticPowerWatts = 14.5f * ampSq;
        h.AnvilSoundPressureLevelDb = h.AcousticPowerWatts > AcousticReferencePowerWatts
            ? Math.Clamp(10.0f * MathF.Log10(h.AcousticPowerWatts / AcousticReferencePowerWatts), 0.0f, 138.0f)
            : 0.0f;

        EmitEvent(microTickIndex, h.HammerId, anvilDiePos, momentumKgMps, h.AnvilRingFreqHz, h.IngotTempK, RuneforgeHammerEventKind.TupImpact);
        EmitEvent(microTickIndex, h.HammerId, anvilDiePos, h.AnvilRingAmplitude01, h.AnvilRingFreqHz, h.IngotTempK, RuneforgeHammerEventKind.AnvilCavernRing);

        // Couple shockwave to UnifiedPotentialField, VolumetricAcousticWaveEngine, and CausalFluxBus
        int bx = (int)MathF.Floor(h.Position.X);
        int by = (int)MathF.Floor(h.Position.Y);
        int bz = (int)MathF.Floor(h.Position.Z);

        if (unifiedField != null)
        {
            unifiedField.AccumulateStressImpulse(bx, by, bz, Math.Clamp(momentumKgMps * 0.0028f, 0.5f, 18.0f));
        }

        if (acousticEngine != null)
        {
            int gx = (int)MathF.Floor(anvilDiePos.X - _acousticGridAnchorWorld.X) + (acousticEngine.DimX / 2);
            int gy = (int)MathF.Floor(anvilDiePos.Y - _acousticGridAnchorWorld.Y) + (acousticEngine.DimY / 2);
            int gz = (int)MathF.Floor(anvilDiePos.Z - _acousticGridAnchorWorld.Z) + (acousticEngine.DimZ / 2);
            if (gx >= 0 && gx < acousticEngine.DimX &&
                gy >= 0 && gy < acousticEngine.DimY &&
                gz >= 0 && gz < acousticEngine.DimZ)
            {
                float impulsePa = Math.Clamp(MathF.Sqrt(h.AcousticPowerWatts) * 2.4f, 0.5f, 52.0f);
                acousticEngine.InjectImpulse(gx, gy, gz, impulsePa);
            }
        }

        if (fluxBus != null)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(
                anvilDiePos,
                Math.Clamp(momentumKgMps * 0.0025f, 0.8f, 14.0f),
                24.0f,
                microTickIndex,
                CausalFluxKind.KineticShockwave,
                FluxSourcePillarId));

            fluxBus.Emit(CausalFluxQuantum.Create(
                h.Position,
                Math.Clamp(energyJ * 0.00025f, 0.4f, 9.5f),
                18.0f,
                microTickIndex,
                CausalFluxKind.SeismicStrain,
                FluxSourcePillarId));
        }

        // Check if foundation stone suffers hairline resonance micro-strain (read-only coupling count)
        if (voxelWorld != null)
        {
            _ = voxelWorld.GetVoxel(bx, by - 1, bz);
            h.CoupledVoxelsCount++;
        }
    }

    private void StepIngotAndQuenchScale(
        ref RuneforgeHammerNode h,
        ulong microTickIndex,
        bool quenchTriggered,
        UnifiedPotentialField? unifiedField,
        DfThermodynamicsEngine? dfThermo,
        CausalFluxBus? fluxBus)
    {
        if (h.QuenchSteamIntensity01 > 0.0f)
        {
            h.QuenchSteamIntensity01 = MathF.Max(0.0f, h.QuenchSteamIntensity01 - (0.48f * FixedDeltaTime));
        }

        if (h.IngotAlloy == RuneforgeIngotAlloy.None || h.IngotMassKg <= 0.05f)
        {
            h.IngotTempK = h.AmbientTempK;
            h.IngotGlow01 = 0.0f;
            h.ForgingPlasticity01 = 0.0f;
            return;
        }

        // Surface oxide scale accumulates slowly whenever hot iron/alloy is exposed above 760 K
        if (h.IngotTempK > 760.0f)
        {
            float scaleGrowthKgPerSec = 0.0085f * Math.Clamp((h.IngotTempK - 760.0f) / 650.0f, 0.0f, 1.4f);
            h.OxideScaleMassKg = Math.Clamp(h.OxideScaleMassKg + (scaleGrowthKgPerSec * FixedDeltaTime), 0.0f, 2.5f);
        }

        // Radiative + convective + anvil-bed conductive cooling
        float surfaceAreaM2 = 0.14f;
        float emissivity = 0.78f;
        float t4 = h.IngotTempK * h.IngotTempK * h.IngotTempK * h.IngotTempK;
        float amb4 = h.AmbientTempK * h.AmbientTempK * h.AmbientTempK * h.AmbientTempK;
        float radiativeW = emissivity * StefanBoltzmannCoeff * surfaceAreaM2 * MathF.Max(0.0f, t4 - amb4);
        float convectiveW = 28.0f * surfaceAreaM2 * (h.IngotTempK - h.AmbientTempK);
        float anvilCondW = 24.0f * (h.IngotTempK - h.AmbientTempK);
        float quenchCoolingW = 0.0f;

        if ((quenchTriggered || h.QuenchPulse != 0) && h.QuenchWaterKg > 0.25f)
        {
            float usedWaterKg = MathF.Min(h.QuenchWaterKg, 4.5f);
            h.QuenchWaterKg = MathF.Max(0.0f, h.QuenchWaterKg - (usedWaterKg * 0.35f));

            if (h.IngotTempK > WaterBoilingTempK + 40.0f)
            {
                float flashRatio = Math.Clamp((h.IngotTempK - WaterBoilingTempK) / 720.0f, 0.15f, 1.0f);
                float steamMassKg = usedWaterKg * 0.38f * flashRatio;
                quenchCoolingW = (steamMassKg * SteamLatentHeatJPerKg) * 0.45f;
                h.QuenchSteamIntensity01 = Math.Clamp(MathF.Max(h.QuenchSteamIntensity01, flashRatio), 0.0f, 1.0f);

                // Thermal shock spalls brittle quenched slag scale explosively
                float spalledKg = MathF.Min(h.OxideScaleMassKg, 0.14f + (0.28f * flashRatio));
                if (spalledKg > 0.01f)
                {
                    h.OxideScaleMassKg = MathF.Max(0.0f, h.OxideScaleMassKg - spalledKg);
                    h.TotalSlagScaleShedKg += spalledKg;
                    Vector3 anvilDiePos = h.Position + new Vector3(0.0f, 1.05f, 0.0f);
                    SpawnSlagScaleBurst(h.HammerId, anvilDiePos, spalledKg, h.IngotTempK, isQuenched: true, microTickIndex);
                    EmitEvent(microTickIndex, h.HammerId, anvilDiePos, spalledKg, h.AnvilRingFreqHz, h.IngotTempK, RuneforgeHammerEventKind.SlagScaleShed);
                }

                Vector3 quenchOrigin = h.Position + new Vector3(0.45f, 1.15f, 0.45f);
                SpawnSteamPlume(
                    h.HammerId,
                    quenchOrigin,
                    2.6f * flashRatio,
                    0.96f,
                    0.82f * flashRatio,
                    Math.Clamp(h.IngotTempK * 0.55f, WaterBoilingTempK, 680.0f),
                    AtmosphericPressureKPa + (220.0f * flashRatio),
                    isQuenchFlash: true);
                EmitEvent(microTickIndex, h.HammerId, quenchOrigin, steamMassKg, h.AnvilRingFreqHz, h.IngotTempK, RuneforgeHammerEventKind.QuenchSteamFlash);

                int bx = (int)MathF.Floor(h.Position.X);
                int by = (int)MathF.Floor(h.Position.Y);
                int bz = (int)MathF.Floor(h.Position.Z);
                if (unifiedField != null)
                {
                    unifiedField.AddFluidMass(bx, by + 1, bz, deltaWaterKg: 0.0f, deltaSiltKg: 0.0f, deltaSteamKg: steamMassKg);
                    unifiedField.AddThermalEnthalpy(bx, by + 1, bz, steamMassKg * 9000.0f);
                }

                if (dfThermo != null)
                {
                    int lx = Math.Clamp((int)MathF.Floor(h.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2), 0, dfThermo.SizeX - 1);
                    int ly = Math.Clamp((int)MathF.Floor(h.Position.Y - _thermoGridAnchorWorld.Y) + 2, 0, dfThermo.SizeY - 1);
                    int lz = Math.Clamp((int)MathF.Floor(h.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2), 0, dfThermo.SizeZ - 1);
                    if (dfThermo.InBounds(lx, ly, lz))
                    {
                        ref DfThermalCell tCell = ref dfThermo.GetCell(lx, ly, lz);
                        float flashUrist = UnifiedCellState.KelvinToUrist(WaterBoilingTempK + (140.0f * flashRatio));
                        tCell.TemperatureUrist += (flashUrist - tCell.TemperatureUrist) * 0.25f;
                    }
                }

                fluxBus?.Emit(CausalFluxQuantum.Create(
                    quenchOrigin,
                    Math.Clamp(steamMassKg * 4.5f, 0.8f, 12.0f),
                    15.0f,
                    microTickIndex,
                    CausalFluxKind.HydrologyPressure,
                    FluxSourcePillarId));
            }
        }

        // Subtle hearth radiant sustain when magma hearth sits beneath anvil so ingot cools realistically without instant freeze
        float hearthSustainW = h.HasMagmaHearthBelow != 0 ? 1150.0f : 0.0f;
        float specificHeat = GetAlloySpecificHeatJPerKgK(h.IngotAlloy);
        float thermalCapJPerK = MathF.Max(1400.0f, h.IngotMassKg * specificHeat);
        float totalLossW = radiativeW + convectiveW + anvilCondW + (quenchCoolingW * 0.08f) - hearthSustainW;
        float dTempK = -(totalLossW * FixedDeltaTime) / thermalCapJPerK;

        h.IngotTempK = Math.Clamp(h.IngotTempK + dTempK, h.AmbientTempK, MaxIngotTempK);
        h.IngotGlow01 = ComputeIngotGlow01(h.IngotTempK);
        h.ForgingPlasticity01 = ComputeAlloyPlasticity01(h.IngotAlloy, h.IngotTempK);
    }

    private void StepAnvilCavernRinging(
        ref RuneforgeHammerNode h,
        ulong microTickIndex,
        VolumetricAcousticWaveEngine? acousticEngine)
    {
        if (h.AnvilRingAmplitude01 <= 0.002f)
        {
            h.AnvilRingAmplitude01 = 0.0f;
            h.AcousticPowerWatts = 0.0f;
            h.AnvilSoundPressureLevelDb = 0.0f;
            return;
        }

        float decayPerSec = h.IsFloodedChoked != 0 ? 4.2f : (h.IsAnchoredInStone != 0 ? 0.85f : 1.45f);
        h.AnvilRingAmplitude01 *= MathF.Exp(-decayPerSec * FixedDeltaTime);
        h.AnvilRingPhaseRad = (h.AnvilRingPhaseRad + (18.0f * FixedDeltaTime)) % MathF.Tau;

        float ampSq = h.AnvilRingAmplitude01 * h.AnvilRingAmplitude01;
        h.AcousticPowerWatts = h.IsFloodedChoked != 0 ? 0.4f * ampSq : 14.5f * ampSq;
        h.AnvilSoundPressureLevelDb = h.AcousticPowerWatts > AcousticReferencePowerWatts
            ? Math.Clamp(10.0f * MathF.Log10(h.AcousticPowerWatts / AcousticReferencePowerWatts), 0.0f, 138.0f)
            : 0.0f;

        if (acousticEngine != null && (microTickIndex % 6UL) == 0UL && h.AcousticPowerWatts > 0.25f)
        {
            int gx = (int)MathF.Floor(h.Position.X - _acousticGridAnchorWorld.X) + (acousticEngine.DimX / 2);
            int gy = (int)MathF.Floor(h.Position.Y + 1.0f - _acousticGridAnchorWorld.Y) + (acousticEngine.DimY / 2);
            int gz = (int)MathF.Floor(h.Position.Z - _acousticGridAnchorWorld.Z) + (acousticEngine.DimZ / 2);
            if (gx >= 0 && gx < acousticEngine.DimX &&
                gy >= 0 && gy < acousticEngine.DimY &&
                gz >= 0 && gz < acousticEngine.DimZ)
            {
                acousticEngine.InjectImpulse(gx, gy, gz, Math.Clamp(MathF.Sqrt(h.AcousticPowerWatts) * 1.4f, 0.1f, 24.0f));
            }
        }
    }

    private void StepActivePlumes(float dt)
    {
        for (int i = 0; i < _plumes.Length; i++)
        {
            ref RuneforgeSteamPlumeNode p = ref _plumes[i];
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
                p.Apex.Y + (p.UpwardVelocityMps * dt * (1.0f - 0.35f * life01)),
                p.Apex.Z);
            p.RadiusMeters += (0.42f + (0.28f * p.HeatIntensity01)) * dt;
            p.SteamDensity01 *= MathF.Exp(-0.85f * dt);
            p.PlumeTempK += (AmbientCavernTempK - p.PlumeTempK) * (0.65f * dt);
        }
    }

    private void StepActiveSlagScales(float dt)
    {
        for (int i = 0; i < _slagScales.Length; i++)
        {
            ref RuneforgeSlagScaleNode s = ref _slagScales[i];
            if (s.IsActive == 0) continue;

            s.AgeSec += dt;
            if (s.AgeSec >= s.MaxLifeSec)
            {
                s.IsActive = 0;
                continue;
            }

            // Ballistic flake fall onto anvil plinth floor (~0.35m below anvil die)
            s.Velocity = new Vector3(s.Velocity.X * (1.0f - (1.8f * dt)), s.Velocity.Y - (GravityMps2 * dt), s.Velocity.Z * (1.0f - (1.8f * dt)));
            Vector3 nextPos = s.Position + (s.Velocity * dt);
            if (nextPos.Y < s.Position.Y && s.Velocity.Y < 0.0f && s.AgeSec > 0.28f && nextPos.Y < MathF.Floor(s.Position.Y) + 0.06f)
            {
                nextPos.Y = MathF.Floor(s.Position.Y) + 0.06f;
                s.Velocity = new Vector3(s.Velocity.X * 0.25f, 0.0f, s.Velocity.Z * 0.25f);
            }
            s.Position = nextPos;
            s.TempK = MathF.Max(AmbientCavernTempK, s.TempK - ((s.IsQuenched != 0 ? 520.0f : 240.0f) * dt));
        }
    }

    private void SpawnSteamPlume(
        uint hammerId,
        Vector3 origin,
        float upwardVelMps,
        float steamDensity01,
        float heatIntensity01,
        float tempK,
        float pressureKPa,
        bool isQuenchFlash)
    {
        int slot = _plumeCursor;
        _plumeCursor = (_plumeCursor + 1) % MaxSteamPlumes;
        _plumes[slot] = new RuneforgeSteamPlumeNode
        {
            SourceHammerId = hammerId,
            Origin = origin,
            Apex = origin + new Vector3(0.0f, 0.55f, 0.0f),
            RadiusMeters = isQuenchFlash ? 0.58f : 0.36f,
            UpwardVelocityMps = Math.Clamp(upwardVelMps, 0.8f, 6.5f),
            SteamDensity01 = Math.Clamp(steamDensity01, 0.1f, 1.0f),
            HeatIntensity01 = Math.Clamp(heatIntensity01, 0.05f, 1.0f),
            PlumeTempK = tempK,
            ExhaustPressureKPa = pressureKPa,
            AgeSec = 0.0f,
            MaxLifeSec = isQuenchFlash ? 2.4f : 1.75f,
            IsQuenchFlash = isQuenchFlash ? (byte)1 : (byte)0,
            IsActive = 1
        };
    }

    private void SpawnSlagScaleBurst(
        uint hammerId,
        Vector3 anvilPos,
        float totalMassKg,
        float tempK,
        bool isQuenched,
        ulong microTickIndex)
    {
        int chipCount = isQuenched ? 4 : 3;
        float perChipMass = totalMassKg / chipCount;
        for (int c = 0; c < chipCount; c++)
        {
            uint hash = (uint)(microTickIndex * 747796405UL + (ulong)(hammerId * 2891336453U) + (ulong)(c * 1664525U));
            float angle = ((hash & 1023U) / 1024.0f) * MathF.Tau;
            float speedH = 1.4f + (((hash >> 10) & 255U) / 255.0f) * (isQuenched ? 2.6f : 1.7f);
            float speedY = 1.6f + (((hash >> 18) & 255U) / 255.0f) * (isQuenched ? 2.8f : 1.5f);

            int slot = _slagCursor;
            _slagCursor = (_slagCursor + 1) % MaxSlagScales;
            _slagScales[slot] = new RuneforgeSlagScaleNode
            {
                SourceHammerId = hammerId,
                Position = anvilPos + new Vector3(MathF.Cos(angle) * 0.22f, 0.06f, MathF.Sin(angle) * 0.22f),
                Velocity = new Vector3(MathF.Cos(angle) * speedH, speedY, MathF.Sin(angle) * speedH),
                MassKg = perChipMass,
                TempK = tempK,
                AgeSec = 0.0f,
                MaxLifeSec = isQuenched ? 2.2f : 1.85f,
                IsQuenched = isQuenched ? (byte)1 : (byte)0,
                IsActive = 1
            };
        }
    }

    private void ClassifyOperationalState(ref RuneforgeHammerNode h)
    {
        if (h.IsFloodedChoked != 0)
        {
            h.OperationalState = RuneforgeHammerState.WaterChoked;
        }
        else if (h.QuenchSteamIntensity01 >= 0.35f)
        {
            h.OperationalState = RuneforgeHammerState.QuenchSteaming;
        }
        else if (h.BoilerPressureKPa >= ReliefValvePressureKPa)
        {
            h.OperationalState = RuneforgeHammerState.BoilerOverpressure;
        }
        else if (h.PistonPhase == RuneforgePistonPhase.DropStroke)
        {
            h.OperationalState = RuneforgeHammerState.DropStrike;
        }
        else if (h.AnvilRingAmplitude01 >= 0.35f)
        {
            h.OperationalState = RuneforgeHammerState.AnvilRinging;
        }
        else if (h.PistonPhase == RuneforgePistonPhase.SteamLift || h.PistonPhase == RuneforgePistonPhase.TopCutoff)
        {
            h.OperationalState = RuneforgeHammerState.TupRaising;
        }
        else if (h.BoilerRuneHeatWatts > 500.0f || h.BoilerPressureKPa > AtmosphericPressureKPa + 10.0f)
        {
            h.OperationalState = RuneforgeHammerState.Pressurizing;
        }
        else
        {
            h.OperationalState = RuneforgeHammerState.Idle;
        }
    }

    private void PublishSnapshot(ulong microTickIndex)
    {
        int activeCount = 0;
        int strikingCount = 0;
        int ringingCount = 0;
        uint totalImpacts = 0u;
        uint totalIngots = 0u;
        float sumPressure = 0.0f;
        float peakPressure = 0.0f;
        float sumIngotTemp = 0.0f;
        int ingotCount = 0;
        float peakSplDb = 0.0f;
        float totalSlagKg = 0.0f;
        float totalAcousticW = 0.0f;
        int totalVoxels = 0;

        for (int i = 0; i < _hammerCount; i++)
        {
            ref readonly RuneforgeHammerNode h = ref _hammers[i];
            if (h.IsActive == 0) continue;

            activeCount++;
            if (h.PistonPhase == RuneforgePistonPhase.DropStroke || h.ImpactPulse != 0) strikingCount++;
            if (h.AnvilRingAmplitude01 >= 0.08f) ringingCount++;
            totalImpacts += h.TotalImpactCount;
            totalIngots += h.CompletedIngotsCount;
            sumPressure += h.BoilerPressureKPa;
            if (h.BoilerPressureKPa > peakPressure) peakPressure = h.BoilerPressureKPa;
            if (h.IngotAlloy != RuneforgeIngotAlloy.None)
            {
                sumIngotTemp += h.IngotTempK;
                ingotCount++;
            }
            if (h.AnvilSoundPressureLevelDb > peakSplDb) peakSplDb = h.AnvilSoundPressureLevelDb;
            totalSlagKg += h.TotalSlagScaleShedKg;
            totalAcousticW += h.AcousticPowerWatts;
            totalVoxels += h.CoupledVoxelsCount;
        }

        int activePlumes = 0;
        for (int p = 0; p < _plumes.Length; p++)
        {
            if (_plumes[p].IsActive != 0) activePlumes++;
        }

        int activeSlags = 0;
        for (int s = 0; s < _slagScales.Length; s++)
        {
            if (_slagScales[s].IsActive != 0) activeSlags++;
        }

        _latestFrame = new RuneforgeSteamHammerSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveHammerCount = activeCount,
            StrikingHammerCount = strikingCount,
            RingingHammerCount = ringingCount,
            ActivePlumeCount = activePlumes,
            ActiveSlagScaleCount = activeSlags,
            EventCount = _eventCount,
            TotalImpactCount = totalImpacts,
            TotalCompletedIngots = totalIngots,
            MeanBoilerPressureKPa = activeCount > 0 ? sumPressure / activeCount : AtmosphericPressureKPa,
            PeakBoilerPressureKPa = peakPressure,
            MeanIngotTempK = ingotCount > 0 ? sumIngotTemp / ingotCount : AmbientCavernTempK,
            PeakAnvilSplDb = peakSplDb,
            TotalSlagScaleShedKg = totalSlagKg,
            TotalAcousticPowerWatts = totalAcousticW,
            CoupledVoxelsStepped = totalVoxels
        };

        RuneforgeSteamHammerSnapshot target = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        target.CopyFrom(
            in _latestFrame,
            _hammers.AsSpan(0, _hammerCount),
            _plumes,
            _slagScales,
            _events.AsSpan(0, _eventCount));
        _snapshotBuffer.Publish(target);
    }

    private int FindHammerIndex(uint hammerId)
    {
        for (int i = 0; i < _hammerCount; i++)
        {
            if (_hammers[i].IsActive != 0 && _hammers[i].HammerId == hammerId)
            {
                return i;
            }
        }
        return -1;
    }

    private void EmitEvent(
        ulong microTickIndex,
        uint hammerId,
        Vector3 worldPos,
        float magnitude,
        float frequencyHz,
        float tempK,
        RuneforgeHammerEventKind kind)
    {
        if (_eventCount >= MaxEvents) return;
        _events[_eventCount++] = new RuneforgeHammerEvent
        {
            MicroTickIndex = microTickIndex,
            HammerId = hammerId,
            WorldPosition = worldPos,
            Magnitude = magnitude,
            FrequencyHz = frequencyHz,
            TempK = tempK,
            Kind = kind,
            Reserved = 0
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeSteamPressureKPa(float boilerTempK, float boilerWaterKg)
    {
        if (boilerTempK <= WaterBoilingTempK || boilerWaterKg <= 0.05f)
        {
            return AtmosphericPressureKPa;
        }

        // Smooth steam saturation curve up to MaxBoilerPressureKPa (~640 K)
        float superheat01 = Math.Clamp((boilerTempK - WaterBoilingTempK) / (MaxBoilerTempK - WaterBoilingTempK), 0.0f, 1.0f);
        float waterPresence01 = Math.Clamp(boilerWaterKg / 8.0f, 0.1f, 1.0f);
        float gaugeKPa = (MaxBoilerPressureKPa - AtmosphericPressureKPa) * MathF.Pow(superheat01, 1.65f) * waterPresence01;
        return Math.Clamp(AtmosphericPressureKPa + gaugeKPa, AtmosphericPressureKPa, MaxBoilerPressureKPa);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeIngotGlow01(float ingotTempK)
    {
        if (ingotTempK <= VisibleGlowStartTempK) return 0.0f;
        return Math.Clamp((ingotTempK - VisibleGlowStartTempK) / (WhiteHeatTempK - VisibleGlowStartTempK), 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeAnvilRingFreqHz(float tupMassKg)
    {
        float massRatio = Math.Clamp(DefaultTupMassKg / MathF.Max(100.0f, tupMassKg), 0.4f, 1.8f);
        return Math.Clamp(BaseAnvilRingFreqHz * MathF.Sqrt(massRatio), 180.0f, 640.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeAlloyPlasticity01(RuneforgeIngotAlloy alloy, float tempK)
    {
        float forgeThresholdK = alloy switch
        {
            RuneforgeIngotAlloy.DwarvenBronze => 780.0f,
            RuneforgeIngotAlloy.MithrilAlloy => 960.0f,
            RuneforgeIngotAlloy.StarIron => 1040.0f,
            RuneforgeIngotAlloy.AdamantFolded => 1120.0f,
            _ => 880.0f
        };
        if (tempK <= forgeThresholdK - 180.0f) return 0.08f;
        return Math.Clamp((tempK - (forgeThresholdK - 180.0f)) / 420.0f, 0.08f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetAlloySpecificHeatJPerKgK(RuneforgeIngotAlloy alloy) => alloy switch
    {
        RuneforgeIngotAlloy.DwarvenBronze => 385.0f,
        RuneforgeIngotAlloy.MithrilAlloy => 520.0f,
        RuneforgeIngotAlloy.StarIron => 475.0f,
        RuneforgeIngotAlloy.AdamantFolded => 560.0f,
        _ => 460.0f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
