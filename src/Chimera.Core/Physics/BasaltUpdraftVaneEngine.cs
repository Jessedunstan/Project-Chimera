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
/// Operating governor discipline for a dwarven basalt updraft vane and runestone flywheel loom.
/// </summary>
public enum BasaltVaneGovernorMode : byte
{
    FreeSpin = 0,
    RunestoneGoverned = 1,
    StallFeathered = 2,
    BrakeLocked = 3,
    LoomOverdrive = 4
}

/// <summary>
/// Live aerodynamic, geothermal, and mechanical state of a <see cref="BasaltUpdraftVaneNode"/>.
/// </summary>
public enum BasaltVaneOperationalState : byte
{
    CalmIdle = 0,
    DraftSpinning = 1,
    LoomWeaving = 2,
    GovernorBraking = 3,
    StallFeathered = 4,
    ChimneySurging = 5,
    WaterChoked = 6
}

/// <summary>
/// Subterranean dwarven cloth grade woven on the rune-loom driven by the flywheel shaft.
/// </summary>
public enum BasaltLoomWeaveGrade : byte
{
    None = 0,
    CaveSilk = 1,
    AshenLinen = 2,
    RunethreadBrocade = 3,
    DwarvenSackcloth = 4,
    GossamerMithril = 5
}

/// <summary>
/// Discrete physical interaction event emitted by <see cref="BasaltUpdraftVaneEngine"/>.
/// </summary>
public enum BasaltUpdraftVaneEventKind : byte
{
    None = 0,
    DraftSurge = 1,
    VaneStallFeathered = 2,
    GovernorBrakeEngaged = 3,
    LoomBoltWoven = 4,
    ChimneyCowlAdjusted = 5,
    FlywheelOverspeedClamp = 6,
    HeroContactSpinTransfer = 7
}

/// <summary>
/// Unmanaged 4-byte-packed state for a vertical-axis basalt-framed sail vane carousel,
/// geothermal chimney draft throat, stone flywheel governor brake, and rune-loom shaft drive.
/// Zero-GC contiguous iteration.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltUpdraftVaneNode
{
    public uint VaneId;
    public Vector3 Position;
    public float FacingYawRad;

    // Subterranean geothermal chimney draft
    public float ChimneyFloorTempK;
    public float ChimneyTopTempK;
    public float AmbientCavernTempK;
    public float ChimneyHeightMeters;
    public float ChimneyThroatRadiusMeters;
    public float CowlAperture01;
    public float ThermalBuoyancyDeltaK;
    public float UpdraftVelocityMps;
    public float DraftMassFlowKgPerSec;
    public float AirDensityKgM3;

    // Vertical-axis basalt-framed sail vanes & stall-feathering
    public float RotorRadiusMeters;
    public float VaneSailAreaM2;
    public float VanePitchRad;
    public float FeatherAngle01;
    public float TargetMaxAngularVelRadPerSec;
    public float AngularVelocityRadPerSec;
    public float RotorAngleRad;
    public float TipSpeedRatio;
    public float AerodynamicTorqueNm;
    public float ShaftPowerWatts;

    // Stone flywheel governor brakes
    public float FlywheelMassKg;
    public float FlywheelRadiusMeters;
    public float FlywheelInertiaKgM2;
    public float FlywheelKineticEnergyJ;
    public float GovernorBrakeEngagement01;
    public float GovernorBrakeTorqueNm;
    public float BrakeShoeHeatK;
    public float BearingFrictionTorqueNm;

    // Rune-loom shaft drive & cloth output
    public float LoomGearRatio;
    public float LoomShaftRpm;
    public float LoomDriveTorqueNm;
    public float LoomShuttleCadenceHz;
    public float LoomTensionN;
    public float WeaveProgress01;
    public float TotalBoltMetersWoven;
    public uint CompletedBoltsCount;

    // Cavern acoustic hum & world coupling
    public float AcousticHumSplDb;
    public float AcousticPowerWatts;
    public int CoupledVoxelsCount;

    public BasaltLoomWeaveGrade WeaveGrade;
    public BasaltVaneGovernorMode GovernorMode;
    public BasaltVaneOperationalState OperationalState;
    public byte IsActive;
    public byte IsAnchoredInBasalt;
    public byte HasGeothermalVentBelow;
    public byte IsFloodedChoked;
    public byte IsStallFeathered;
    public byte GovernorBrakeActive;
    public byte LoomEngaged;
    public byte SurgePulse;

    /// <summary>Chimney hearth temperature in Celsius.</summary>
    public readonly float ChimneyFloorTempC => SimulationConstants.KelvinToCelsius(ChimneyFloorTempK);

    /// <summary>Ambient cavern temperature in Celsius.</summary>
    public readonly float AmbientTempC => SimulationConstants.KelvinToCelsius(AmbientCavernTempK);

    /// <summary>True when buoyant thermal draft rises actively through the chimney throat.</summary>
    public readonly bool IsDrafting =>
        IsActive != 0 && IsFloodedChoked == 0 && UpdraftVelocityMps >= 1.25f;

    /// <summary>True when shaft speed is driving the rune-loom shuttle.</summary>
    public readonly bool IsWeaving =>
        IsActive != 0 && LoomEngaged != 0 && WeaveGrade != BasaltLoomWeaveGrade.None && LoomShaftRpm >= 12.0f;
}

/// <summary>
/// Unmanaged rising thermal chimney updraft plume emitted above a basalt vane carousel.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltUpdraftPlumeNode
{
    public uint SourceVaneId;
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
/// Fixed unmanaged telemetry event emitted by <see cref="BasaltUpdraftVaneEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltUpdraftVaneEvent
{
    public ulong MicroTickIndex;
    public uint VaneId;
    public Vector3 WorldPosition;
    public float Magnitude;
    public float AngularVelocityRadPerSec;
    public float TempK;
    public BasaltUpdraftVaneEventKind Kind;
    public byte Reserved;
}

/// <summary>
/// Unmanaged per-tick telemetry summary emitted by <see cref="BasaltUpdraftVaneEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltUpdraftVaneSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveVaneCount;
    public int SpinningVaneCount;
    public int FeatheredVaneCount;
    public int BrakingVaneCount;
    public int WeavingLoomCount;
    public int ActivePlumeCount;
    public int EventCount;
    public uint TotalCompletedBolts;
    public float MeanUpdraftVelocityMps;
    public float PeakUpdraftVelocityMps;
    public float MeanAngularVelocityRadPerSec;
    public float TotalShaftPowerWatts;
    public float TotalFlywheelEnergyJ;
    public float TotalBoltMetersWoven;
    public float PeakAcousticSplDb;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated snapshot packet exchanged lock-free through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class BasaltUpdraftVaneSnapshot
{
    public bool Initialized;
    public BasaltUpdraftVaneSnapshotFrame Frame;
    public readonly BasaltUpdraftVaneNode[] Vanes =
        new BasaltUpdraftVaneNode[BasaltUpdraftVaneEngine.MaxVanes];
    public readonly BasaltUpdraftPlumeNode[] Plumes =
        new BasaltUpdraftPlumeNode[BasaltUpdraftVaneEngine.MaxPlumes];
    public readonly BasaltUpdraftVaneEvent[] Events =
        new BasaltUpdraftVaneEvent[BasaltUpdraftVaneEngine.MaxEvents];
    public int VaneCount;
    public int PlumeCount;
    public int EventCount;

    public void CopyFrom(
        in BasaltUpdraftVaneSnapshotFrame frame,
        ReadOnlySpan<BasaltUpdraftVaneNode> sourceVanes,
        ReadOnlySpan<BasaltUpdraftPlumeNode> sourcePlumes,
        ReadOnlySpan<BasaltUpdraftVaneEvent> sourceEvents)
    {
        Initialized = true;
        Frame = frame;

        int vCount = Math.Min(sourceVanes.Length, Vanes.Length);
        sourceVanes.Slice(0, vCount).CopyTo(Vanes);
        VaneCount = vCount;

        int pCount = Math.Min(sourcePlumes.Length, Plumes.Length);
        sourcePlumes.Slice(0, pCount).CopyTo(Plumes);
        PlumeCount = pCount;

        int eCount = Math.Min(sourceEvents.Length, Events.Length);
        sourceEvents.Slice(0, eCount).CopyTo(Events);
        EventCount = eCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Basalt Updraft Vane, Cavern Draft Windmill, and Runestone Flywheel Loom engine.
/// Simulates vertical-axis basalt-framed sail vanes, geothermal chimney stack-effect draft velocity,
/// stone flywheel governor brakes, aerodynamic vane stall-feathering, and rune-loom shaft drive
/// coupled to <see cref="IVoxelVolume"/> (<see cref="VoxelWorld"/>), <see cref="UnifiedPotentialField"/>,
/// <see cref="DfThermodynamicsEngine"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class BasaltUpdraftVaneEngine
{
    public const int MaxVanes = 16;
    public const int MaxPlumes = 32;
    public const int MaxEvents = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float AmbientCavernTempK = 290.15f;
    public const float DefaultChimneyTempK = 520.0f;
    public const float MinChimneyTempK = 250.0f;
    public const float MaxChimneyTempK = 1150.0f;

    public const float DefaultChimneyHeightMeters = 4.50f;
    public const float DefaultChimneyThroatRadiusMeters = 0.92f;
    public const float DefaultRotorRadiusMeters = 1.35f;
    public const float MinRotorRadiusMeters = 0.75f;
    public const float MaxRotorRadiusMeters = 2.60f;
    public const float DefaultFlywheelMassKg = 360.0f;
    public const float MinFlywheelMassKg = 120.0f;
    public const float MaxFlywheelMassKg = 1200.0f;
    public const float DefaultFlywheelRadiusMeters = 0.85f;
    public const float DefaultTargetMaxAngularVelRadPerSec = 7.50f;
    public const float StallFeatherThresholdMps = 11.50f;
    public const float MaxAngularVelocityRadPerSec = 18.0f;

    private const float GravityMps2 = 9.81f;
    private const float ReferenceAirDensityKgM3 = 1.204f;
    private const float AcousticReferencePowerWatts = 1.0e-12f;
    private const float BoltLengthMeters = 12.0f;
    private const byte FluxSourcePillarId = 26;

    private readonly BasaltUpdraftVaneNode[] _vanes = new BasaltUpdraftVaneNode[MaxVanes];
    private readonly BasaltUpdraftPlumeNode[] _plumes = new BasaltUpdraftPlumeNode[MaxPlumes];
    private readonly BasaltUpdraftVaneEvent[] _events = new BasaltUpdraftVaneEvent[MaxEvents];

    private int _vaneCount;
    private int _plumeCursor;
    private int _eventCount;
    private uint _nextVaneId = 1u;
    private BasaltUpdraftVaneSnapshotFrame _latestFrame;

    private readonly BasaltUpdraftVaneSnapshot _backBufferA = new();
    private readonly BasaltUpdraftVaneSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<BasaltUpdraftVaneSnapshot> _snapshotBuffer;
    private bool _useBufferA;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private DfThermodynamicsEngine? _dfThermo;
    private Vector3 _thermoGridAnchorWorld;

    public BasaltUpdraftVaneEngine()
    {
        _backBufferA.Initialized = true;
        _snapshotBuffer = new DoubleBufferedSnapshot<BasaltUpdraftVaneSnapshot>(_backBufferA);
    }

    public int VaneCount => _vaneCount;
    public int EventCount => _eventCount;
    public Vector3 ThermoGridAnchorWorld => _thermoGridAnchorWorld;
    public ref readonly BasaltUpdraftVaneSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<BasaltUpdraftVaneNode> Vanes => _vanes.AsSpan(0, _vaneCount);
    public ReadOnlySpan<BasaltUpdraftPlumeNode> Plumes => _plumes;
    public ReadOnlySpan<BasaltUpdraftVaneEvent> RecentEvents => _events.AsSpan(0, _eventCount);
    public DoubleBufferedSnapshot<BasaltUpdraftVaneSnapshot> SnapshotBuffer => _snapshotBuffer;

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
        Array.Clear(_vanes, 0, _vanes.Length);
        Array.Clear(_plumes, 0, _plumes.Length);
        Array.Clear(_events, 0, _events.Length);

        _vaneCount = 0;
        _plumeCursor = 0;
        _eventCount = 0;
        _nextVaneId = 1u;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<BasaltUpdraftVaneNode>.Empty,
            ReadOnlySpan<BasaltUpdraftPlumeNode>.Empty,
            ReadOnlySpan<BasaltUpdraftVaneEvent>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<BasaltUpdraftVaneNode>.Empty,
            ReadOnlySpan<BasaltUpdraftPlumeNode>.Empty,
            ReadOnlySpan<BasaltUpdraftVaneEvent>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterVane(
        Vector3 position,
        float facingYawRad = 0.0f,
        float rotorRadiusMeters = DefaultRotorRadiusMeters,
        float flywheelMassKg = DefaultFlywheelMassKg,
        float initialChimneyTempK = DefaultChimneyTempK,
        float cowlAperture01 = 0.85f,
        float targetMaxAngularVelRadPerSec = DefaultTargetMaxAngularVelRadPerSec,
        BasaltLoomWeaveGrade weaveGrade = BasaltLoomWeaveGrade.RunethreadBrocade,
        BasaltVaneGovernorMode governorMode = BasaltVaneGovernorMode.RunestoneGoverned)
    {
        if (!IsFiniteVector(position) || _vaneCount >= MaxVanes)
        {
            return 0u;
        }

        float safeYaw = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f;
        float safeRotorR = Math.Clamp(
            float.IsFinite(rotorRadiusMeters) ? rotorRadiusMeters : DefaultRotorRadiusMeters,
            MinRotorRadiusMeters,
            MaxRotorRadiusMeters);
        float safeFlyMass = Math.Clamp(
            float.IsFinite(flywheelMassKg) ? flywheelMassKg : DefaultFlywheelMassKg,
            MinFlywheelMassKg,
            MaxFlywheelMassKg);
        float safeChimneyK = Math.Clamp(
            float.IsFinite(initialChimneyTempK) ? initialChimneyTempK : DefaultChimneyTempK,
            MinChimneyTempK,
            MaxChimneyTempK);
        float safeAperture = Math.Clamp(
            float.IsFinite(cowlAperture01) ? cowlAperture01 : 0.85f,
            0.0f,
            1.0f);
        float safeMaxOmega = Math.Clamp(
            float.IsFinite(targetMaxAngularVelRadPerSec) ? targetMaxAngularVelRadPerSec : DefaultTargetMaxAngularVelRadPerSec,
            1.5f,
            MaxAngularVelocityRadPerSec);

        float flywheelRadius = DefaultFlywheelRadiusMeters * (safeRotorR / DefaultRotorRadiusMeters);
        float inertiaKgM2 = 0.5f * safeFlyMass * flywheelRadius * flywheelRadius;
        float sailAreaM2 = 6.0f * (safeRotorR * 0.72f) * 1.45f; // 6 vertical basalt-framed sail blades
        float initialOmega = safeAperture > 0.1f && governorMode != BasaltVaneGovernorMode.BrakeLocked ? 2.6f : 0.0f;

        uint id = _nextVaneId++;
        int idx = _vaneCount++;
        _vanes[idx] = new BasaltUpdraftVaneNode
        {
            VaneId = id,
            Position = position,
            FacingYawRad = safeYaw,
            ChimneyFloorTempK = safeChimneyK,
            ChimneyTopTempK = MathF.Max(AmbientCavernTempK, safeChimneyK * 0.82f),
            AmbientCavernTempK = AmbientCavernTempK,
            ChimneyHeightMeters = DefaultChimneyHeightMeters,
            ChimneyThroatRadiusMeters = DefaultChimneyThroatRadiusMeters,
            CowlAperture01 = safeAperture,
            ThermalBuoyancyDeltaK = MathF.Max(0.0f, safeChimneyK - AmbientCavernTempK),
            UpdraftVelocityMps = 0.0f,
            DraftMassFlowKgPerSec = 0.0f,
            AirDensityKgM3 = ReferenceAirDensityKgM3,
            RotorRadiusMeters = safeRotorR,
            VaneSailAreaM2 = sailAreaM2,
            VanePitchRad = 0.22f,
            FeatherAngle01 = governorMode == BasaltVaneGovernorMode.StallFeathered ? 1.0f : 0.0f,
            TargetMaxAngularVelRadPerSec = safeMaxOmega,
            AngularVelocityRadPerSec = initialOmega,
            RotorAngleRad = 0.0f,
            TipSpeedRatio = 0.0f,
            AerodynamicTorqueNm = 0.0f,
            ShaftPowerWatts = 0.0f,
            FlywheelMassKg = safeFlyMass,
            FlywheelRadiusMeters = flywheelRadius,
            FlywheelInertiaKgM2 = inertiaKgM2,
            FlywheelKineticEnergyJ = 0.5f * inertiaKgM2 * initialOmega * initialOmega,
            GovernorBrakeEngagement01 = governorMode == BasaltVaneGovernorMode.BrakeLocked ? 1.0f : 0.0f,
            GovernorBrakeTorqueNm = 0.0f,
            BrakeShoeHeatK = AmbientCavernTempK,
            BearingFrictionTorqueNm = 4.5f,
            LoomGearRatio = 2.4f,
            LoomShaftRpm = 0.0f,
            LoomDriveTorqueNm = 0.0f,
            LoomShuttleCadenceHz = 0.0f,
            LoomTensionN = GetWeaveGradeTensionN(weaveGrade),
            WeaveProgress01 = 0.0f,
            TotalBoltMetersWoven = 0.0f,
            CompletedBoltsCount = 0u,
            AcousticHumSplDb = 0.0f,
            AcousticPowerWatts = 0.0f,
            CoupledVoxelsCount = 0,
            WeaveGrade = weaveGrade,
            GovernorMode = governorMode,
            OperationalState = BasaltVaneOperationalState.DraftSpinning,
            IsActive = 1,
            IsAnchoredInBasalt = 1,
            HasGeothermalVentBelow = 0,
            IsFloodedChoked = 0,
            IsStallFeathered = governorMode == BasaltVaneGovernorMode.StallFeathered ? (byte)1 : (byte)0,
            GovernorBrakeActive = governorMode == BasaltVaneGovernorMode.BrakeLocked ? (byte)1 : (byte)0,
            LoomEngaged = weaveGrade != BasaltLoomWeaveGrade.None ? (byte)1 : (byte)0,
            SurgePulse = 0
        };

        return id;
    }

    public bool SetGovernorMode(uint vaneId, BasaltVaneGovernorMode mode)
    {
        int idx = FindVaneIndex(vaneId);
        if (idx < 0) return false;

        _vanes[idx].GovernorMode = mode;
        return true;
    }

    public bool SetCowlAperture(uint vaneId, float aperture01)
    {
        int idx = FindVaneIndex(vaneId);
        if (idx < 0) return false;

        _vanes[idx].CowlAperture01 = Math.Clamp(float.IsFinite(aperture01) ? aperture01 : 0.85f, 0.0f, 1.0f);
        EmitEvent(0UL, vaneId, _vanes[idx].Position, _vanes[idx].CowlAperture01, _vanes[idx].AngularVelocityRadPerSec, _vanes[idx].ChimneyFloorTempK, BasaltUpdraftVaneEventKind.ChimneyCowlAdjusted);
        return true;
    }

    public bool SetWeaveGrade(uint vaneId, BasaltLoomWeaveGrade grade)
    {
        int idx = FindVaneIndex(vaneId);
        if (idx < 0) return false;

        ref BasaltUpdraftVaneNode v = ref _vanes[idx];
        v.WeaveGrade = grade;
        v.LoomEngaged = grade != BasaltLoomWeaveGrade.None ? (byte)1 : (byte)0;
        v.LoomTensionN = GetWeaveGradeTensionN(grade);
        return true;
    }

    public bool StokeChimneyHearth(uint vaneId, float targetTempK, float boostAperture01 = 1.0f)
    {
        int idx = FindVaneIndex(vaneId);
        if (idx < 0) return false;

        ref BasaltUpdraftVaneNode v = ref _vanes[idx];
        if (float.IsFinite(targetTempK))
        {
            v.ChimneyFloorTempK = Math.Clamp(targetTempK, MinChimneyTempK, MaxChimneyTempK);
        }
        if (float.IsFinite(boostAperture01))
        {
            v.CowlAperture01 = Math.Clamp(boostAperture01, 0.0f, 1.0f);
        }
        v.SurgePulse = 1;
        return true;
    }

    public bool TriggerManualBrake(uint vaneId, bool engaged)
    {
        int idx = FindVaneIndex(vaneId);
        if (idx < 0) return false;

        ref BasaltUpdraftVaneNode v = ref _vanes[idx];
        v.GovernorMode = engaged ? BasaltVaneGovernorMode.BrakeLocked : BasaltVaneGovernorMode.RunestoneGoverned;
        if (engaged)
        {
            EmitEvent(0UL, vaneId, v.Position, 1.0f, v.AngularVelocityRadPerSec, v.BrakeShoeHeatK, BasaltUpdraftVaneEventKind.GovernorBrakeEngaged);
        }
        return true;
    }

    public bool SetTargetAngularSpeed(uint vaneId, float maxRadPerSec)
    {
        int idx = FindVaneIndex(vaneId);
        if (idx < 0) return false;

        _vanes[idx].TargetMaxAngularVelRadPerSec = Math.Clamp(
            float.IsFinite(maxRadPerSec) ? maxRadPerSec : DefaultTargetMaxAngularVelRadPerSec,
            1.5f,
            MaxAngularVelocityRadPerSec);
        return true;
    }

    /// <summary>
    /// Resolves physical Hero collision against basalt chimney pedestals, spinning sail-vane rotor sweeps,
    /// and rising geothermal updraft columns. Returns true if Hero position or velocity was modified.
    /// </summary>
    public bool ResolveHeroCollision(
        ref Vector3 heroPosition,
        ref Vector3 heroVelocity,
        ref bool isGrounded,
        float heroRadius = 0.35f,
        float heroHeight = 1.75f,
        ulong microTickIndex = 0UL)
    {
        bool touchedAny = false;
        float safeRadius = Math.Clamp(heroRadius, 0.15f, 1.2f);
        float safeHeight = Math.Clamp(heroHeight, 0.8f, 3.0f);

        Span<BasaltUpdraftVaneNode> vanes = _vanes.AsSpan(0, _vaneCount);
        for (int i = 0; i < vanes.Length; i++)
        {
            ref BasaltUpdraftVaneNode v = ref vanes[i];
            if (v.IsActive == 0) continue;

            float dx = heroPosition.X - v.Position.X;
            float dz = heroPosition.Z - v.Position.Z;
            float horizDistSq = (dx * dx) + (dz * dz);
            float dy = heroPosition.Y - v.Position.Y;

            // 1. Solid octagonal basalt chimney plinth & central spindle (0.0m .. 1.05m plinth + 3.8m axle)
            const float plinthRadius = 1.05f;
            const float plinthTopY = 0.92f;
            if (dy >= -0.25f && dy <= plinthTopY && horizDistSq < (plinthRadius + safeRadius) * (plinthRadius + safeRadius))
            {
                float dist = MathF.Sqrt(MathF.Max(1e-6f, horizDistSq));
                // Step onto plinth top if Hero feet are near the top rim
                if (dy >= plinthTopY - 0.36f && heroVelocity.Y <= 0.4f)
                {
                    heroPosition.Y = v.Position.Y + plinthTopY;
                    if (heroVelocity.Y < 0.0f) heroVelocity.Y = 0.0f;
                    isGrounded = true;
                    touchedAny = true;
                }
                else
                {
                    float nx = dist > 1e-4f ? dx / dist : 1.0f;
                    float nz = dist > 1e-4f ? dz / dist : 0.0f;
                    float pushOut = (plinthRadius + safeRadius) - dist;
                    heroPosition.X += nx * pushOut;
                    heroPosition.Z += nz * pushOut;
                    float vn = (heroVelocity.X * nx) + (heroVelocity.Z * nz);
                    if (vn < 0.0f)
                    {
                        heroVelocity.X -= vn * nx;
                        heroVelocity.Z -= vn * nz;
                    }
                    touchedAny = true;
                }
            }

            // 2. Central vertical basalt-iron spindle & rune-loom housing collision (1.0m .. 3.8m)
            const float spindleRadius = 0.24f;
            if (dy >= plinthTopY - 0.1f && dy <= 3.85f && horizDistSq < (spindleRadius + safeRadius) * (spindleRadius + safeRadius))
            {
                float dist = MathF.Sqrt(MathF.Max(1e-6f, horizDistSq));
                float nx = dist > 1e-4f ? dx / dist : 1.0f;
                float nz = dist > 1e-4f ? dz / dist : 0.0f;
                float pushOut = (spindleRadius + safeRadius) - dist;
                heroPosition.X += nx * pushOut;
                heroPosition.Z += nz * pushOut;
                touchedAny = true;
            }

            // 3. Spinning basalt-framed sail vane sweep contact (1.1m .. 3.1m elevation)
            float rotorReach = v.RotorRadiusMeters + safeRadius;
            if (dy + safeHeight > 1.15f && dy < 3.15f &&
                horizDistSq > 0.08f && horizDistSq < rotorReach * rotorReach &&
                v.AngularVelocityRadPerSec > 0.85f)
            {
                float dist = MathF.Sqrt(horizDistSq);
                float nx = dx / dist;
                float nz = dz / dist;
                // Tangential vane sweep direction (CCW/CW around Y)
                float tx = -nz;
                float tz = nx;
                float bladeTipSpeed = v.AngularVelocityRadPerSec * dist * (1.0f - 0.55f * v.FeatherAngle01);
                float knock = Math.Clamp(bladeTipSpeed * 0.42f, 0.6f, 5.8f);

                heroVelocity.X += ((nx * 1.35f) + (tx * knock)) * FixedDeltaTime * 8.0f;
                heroVelocity.Z += ((nz * 1.35f) + (tz * knock)) * FixedDeltaTime * 8.0f;
                // Hero impact briefly resists & sheds a fraction of rotor angular momentum
                v.AngularVelocityRadPerSec = MathF.Max(0.0f, v.AngularVelocityRadPerSec - (0.35f * FixedDeltaTime));
                touchedAny = true;

                if ((microTickIndex % 15UL) == 0UL)
                {
                    EmitEvent(microTickIndex, v.VaneId, heroPosition, knock, v.AngularVelocityRadPerSec, v.ChimneyFloorTempK, BasaltUpdraftVaneEventKind.HeroContactSpinTransfer);
                }
            }

            // 4. Buoyant geothermal chimney updraft column lift above cowl (1.0m .. 9.5m)
            float plumeRadius = v.ChimneyThroatRadiusMeters * 1.35f;
            if (v.IsDrafting && dy >= 0.85f && dy <= 9.5f && horizDistSq <= plumeRadius * plumeRadius)
            {
                float heightFade = 1.0f - Math.Clamp((dy - 1.0f) / 8.5f, 0.0f, 1.0f);
                float updraftBoost = Math.Clamp(v.UpdraftVelocityMps * 1.18f * heightFade, 0.0f, 14.5f);
                if (heroVelocity.Y < updraftBoost * 0.62f)
                {
                    heroVelocity.Y += updraftBoost * FixedDeltaTime * 1.45f;
                    isGrounded = false;
                    touchedAny = true;
                }
            }
        }

        return touchedAny;
    }

    /// <summary>
    /// Advances all basalt updraft vanes, stone flywheel governors, rune-looms, and thermal plumes
    /// by exactly one 60 Hz micro-tick (0-byte steady-state GC).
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

        Span<BasaltUpdraftVaneNode> vanes = _vanes.AsSpan(0, _vaneCount);
        for (int i = 0; i < vanes.Length; i++)
        {
            ref BasaltUpdraftVaneNode v = ref vanes[i];
            if (v.IsActive == 0) continue;

            v.CoupledVoxelsCount = 0;
            bool surgeRequested = v.SurgePulse != 0;
            v.SurgePulse = 0;

            int bx = (int)MathF.Floor(v.Position.X);
            int by = (int)MathF.Floor(v.Position.Y);
            int bz = (int)MathF.Floor(v.Position.Z);

            // 1. Sample IVoxelVolume foundation, geothermal magma hearth, shaft clearance, and floodwater choke
            float ambientTempSumK = 0.0f;
            float ambientTempCount = 0.0f;
            bool anchoredInBasalt = voxelVolume == null;
            bool geoVentBelow = false;
            bool chimneyFlooded = false;
            int blockedShaftVoxels = 0;

            if (voxelVolume != null)
            {
                Voxel baseVoxel = voxelVolume.GetVoxel(bx, by - 1, bz);
                v.CoupledVoxelsCount++;
                if (baseVoxel.IsSolid)
                {
                    MaterialCategory cat = MaterialRegistry.GetProperties(baseVoxel.Material).Category;
                    anchoredInBasalt =
                        baseVoxel.Material == MaterialId.RockBasalt ||
                        cat == MaterialCategory.IgneousExtrusiveRock ||
                        cat == MaterialCategory.IgneousIntrusiveRock ||
                        cat == MaterialCategory.MetamorphicRock;
                }

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        Voxel sub = voxelVolume.GetVoxel(bx + dx, by - 2, bz + dz);
                        v.CoupledVoxelsCount++;
                        if (sub.Material == MaterialId.LiquidMagma || sub.TemperatureK >= 860)
                        {
                            geoVentBelow = true;
                        }
                        if (sub.TemperatureK > 0)
                        {
                            ambientTempSumK += Math.Clamp((float)sub.TemperatureK, 240.0f, 1150.0f);
                            ambientTempCount += 1.0f;
                        }

                        Voxel throat = voxelVolume.GetVoxel(bx + dx, by, bz + dz);
                        v.CoupledVoxelsCount++;
                        if (throat.IsFluid && throat.FluidDepth1To7 >= 4 && throat.Material == MaterialId.LiquidWater)
                        {
                            chimneyFlooded = true;
                        }
                    }
                }

                for (int dy = 2; dy <= 5; dy++)
                {
                    Voxel shaftAir = voxelVolume.GetVoxel(bx, by + dy, bz);
                    v.CoupledVoxelsCount++;
                    if (shaftAir.IsSolid)
                    {
                        blockedShaftVoxels++;
                    }
                }
            }

            // 2. Sample UnifiedPotentialField, DfThermodynamicsEngine, and CausalFluxBus
            float externalThermalFlux = 0.0f;
            if (unifiedField != null && unifiedField.TryGetCell(bx, by, bz, out UnifiedCellState uCell))
            {
                v.CoupledVoxelsCount++;
                if (float.IsFinite(uCell.TemperatureKelvin))
                {
                    ambientTempSumK += Math.Clamp(uCell.TemperatureKelvin, 240.0f, 1150.0f);
                    ambientTempCount += 1.0f;
                }
                if (float.IsFinite(uCell.WaterMassKg) && uCell.WaterMassKg > 580.0f)
                {
                    chimneyFlooded = true;
                }
            }

            if (dfThermo != null)
            {
                int lx = Math.Clamp((int)MathF.Floor(v.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2), 0, dfThermo.SizeX - 1);
                int ly = Math.Clamp((int)MathF.Floor(v.Position.Y - _thermoGridAnchorWorld.Y) + 1, 0, dfThermo.SizeY - 1);
                int lz = Math.Clamp((int)MathF.Floor(v.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2), 0, dfThermo.SizeZ - 1);
                if (dfThermo.InBounds(lx, ly, lz))
                {
                    ref readonly DfThermalCell tCell = ref dfThermo.GetCell(lx, ly, lz);
                    float tK = Math.Clamp(UnifiedCellState.UristToKelvin(tCell.TemperatureUrist), 240.0f, 1200.0f);
                    ambientTempSumK += tK;
                    ambientTempCount += 1.0f;
                }
            }

            if (fluxBus != null)
            {
                float tf = fluxBus.Sample(v.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(tf) && tf > 0.0f)
                {
                    externalThermalFlux = Math.Clamp(tf, 0.0f, 20.0f);
                }
            }

            float targetAmbientK = ambientTempCount > 0.0f
                ? Math.Clamp(ambientTempSumK / ambientTempCount, 240.0f, 700.0f)
                : AmbientCavernTempK;
            v.AmbientCavernTempK += (targetAmbientK - v.AmbientCavernTempK) * 0.08f;
            v.IsAnchoredInBasalt = anchoredInBasalt ? (byte)1 : (byte)0;
            v.HasGeothermalVentBelow = geoVentBelow ? (byte)1 : (byte)0;
            v.IsFloodedChoked = chimneyFlooded ? (byte)1 : (byte)0;

            // 3. Geothermal Chimney Stack-Effect Updraft Velocity
            StepChimneyDraft(ref v, microTickIndex, blockedShaftVoxels, externalThermalFlux, surgeRequested);

            // 4. Vertical-Axis Sail Vane Stall-Feathering & Aerodynamic Torque
            StepSailVanesAndFeathering(ref v, microTickIndex);

            // 5. Stone Flywheel Governor Brake & Rotational Integration
            StepFlywheelGovernorAndLoom(ref v, microTickIndex);

            // 6. Push thermal mixing & acoustic hum into DfThermodynamicsEngine and CausalFluxBus
            if (dfThermo != null && (microTickIndex % 4UL) == 0UL)
            {
                int lx = Math.Clamp((int)MathF.Floor(v.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2), 0, dfThermo.SizeX - 1);
                int ly = Math.Clamp((int)MathF.Floor(v.Position.Y + 2.0f - _thermoGridAnchorWorld.Y), 0, dfThermo.SizeY - 1);
                int lz = Math.Clamp((int)MathF.Floor(v.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2), 0, dfThermo.SizeZ - 1);
                if (dfThermo.InBounds(lx, ly, lz))
                {
                    ref DfThermalCell tCell = ref dfThermo.GetCell(lx, ly, lz);
                    float ventMixK = Math.Clamp(v.ChimneyTopTempK + (v.BrakeShoeHeatK - v.AmbientCavernTempK) * 0.15f, 240.0f, 1050.0f);
                    float targetUrist = UnifiedCellState.KelvinToUrist(ventMixK);
                    tCell.TemperatureUrist += (targetUrist - tCell.TemperatureUrist) * 0.16f;
                }
            }

            if (unifiedField != null && v.IsDrafting && (microTickIndex % 8UL) == 0UL)
            {
                unifiedField.AddThermalEnthalpy(bx, by + 2, bz, Math.Clamp(v.DraftMassFlowKgPerSec * 120.0f, 10.0f, 2400.0f));
            }

            if (fluxBus != null && (microTickIndex % 16UL) == 0UL && v.IsDrafting)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    v.Position + new Vector3(0.0f, 3.2f, 0.0f),
                    Math.Clamp((v.ThermalBuoyancyDeltaK * 0.015f) + (v.UpdraftVelocityMps * 0.25f), 0.3f, 9.5f),
                    14.0f,
                    microTickIndex,
                    CausalFluxKind.Thermal,
                    FluxSourcePillarId));
            }

            // 7. Emit visible thermal updraft plume periodically
            if (v.IsDrafting && (microTickIndex % (v.UpdraftVelocityMps > StallFeatherThresholdMps ? 10UL : 22UL)) == 0UL)
            {
                Vector3 plumeOrigin = v.Position + new Vector3(0.0f, 2.85f, 0.0f);
                float heat01 = Math.Clamp((v.ChimneyTopTempK - v.AmbientCavernTempK) / 360.0f, 0.05f, 1.0f);
                SpawnUpdraftPlume(
                    v.VaneId,
                    plumeOrigin,
                    v.UpdraftVelocityMps * 0.65f,
                    Math.Clamp(v.CowlAperture01 * 0.85f, 0.15f, 1.0f),
                    heat01,
                    v.ChimneyTopTempK,
                    isSurge: surgeRequested || v.UpdraftVelocityMps >= StallFeatherThresholdMps);
            }

            ClassifyOperationalState(ref v);
        }

        PublishSnapshot(microTickIndex);
    }

    public void CaptureSnapshot(BasaltUpdraftVaneSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _vanes.AsSpan(0, _vaneCount),
            _plumes,
            _events.AsSpan(0, _eventCount));
    }

    private void StepChimneyDraft(
        ref BasaltUpdraftVaneNode v,
        ulong microTickIndex,
        int blockedShaftVoxels,
        float externalThermalFlux,
        bool surgeRequested)
    {
        // Geothermal vent / hearth heating vs floodwater quenching & cavern cooling
        float geothermalSustainK = v.HasGeothermalVentBelow != 0 ? 640.0f : 495.0f;
        float fluxBoostK = externalThermalFlux * 16.0f;
        float targetFloorK = v.IsFloodedChoked != 0
            ? v.AmbientCavernTempK + 8.0f
            : Math.Clamp(MathF.Max(v.ChimneyFloorTempK, geothermalSustainK) + fluxBoostK, MinChimneyTempK, MaxChimneyTempK);

        // Gentle equilibration toward steady geothermal chimney temperature
        float coolRate = v.IsFloodedChoked != 0 ? 1.85f : 0.045f;
        v.ChimneyFloorTempK += (targetFloorK - v.ChimneyFloorTempK) * coolRate * FixedDeltaTime;
        if (surgeRequested)
        {
            v.ChimneyFloorTempK = Math.Clamp(v.ChimneyFloorTempK + 115.0f, MinChimneyTempK, MaxChimneyTempK);
        }

        v.ThermalBuoyancyDeltaK = MathF.Max(0.0f, v.ChimneyFloorTempK - v.AmbientCavernTempK);
        v.ChimneyTopTempK = v.AmbientCavernTempK + (v.ThermalBuoyancyDeltaK * (0.58f + (0.24f * v.CowlAperture01)));
        v.AirDensityKgM3 = ReferenceAirDensityKgM3 * (293.15f / MathF.Max(220.0f, v.ChimneyTopTempK));

        float blockageFactor = Math.Clamp(1.0f - (blockedShaftVoxels * 0.22f), 0.12f, 1.0f);
        if (v.IsFloodedChoked != 0)
        {
            v.UpdraftVelocityMps = 0.0f;
            v.DraftMassFlowKgPerSec = 0.0f;
            return;
        }

        // Stack effect: v = Cd * aperture * sqrt(2 * g * H * dT / T_amb)
        const float dischargeCoeff = 0.78f;
        float buoyancyTerm = 2.0f * GravityMps2 * v.ChimneyHeightMeters * (v.ThermalBuoyancyDeltaK / MathF.Max(220.0f, v.AmbientCavernTempK));
        float rawStackVelMps = dischargeCoeff * MathF.Sqrt(MathF.Max(0.0f, buoyancyTerm));
        float surgeWave = 1.0f + (0.09f * MathF.Sin((microTickIndex * 0.045f) + (v.VaneId * 1.1f)));
        float targetVelMps = rawStackVelMps * v.CowlAperture01 * blockageFactor * surgeWave;

        v.UpdraftVelocityMps += (targetVelMps - v.UpdraftVelocityMps) * 0.14f;
        float throatAreaM2 = MathF.PI * v.ChimneyThroatRadiusMeters * v.ChimneyThroatRadiusMeters;
        v.DraftMassFlowKgPerSec = v.AirDensityKgM3 * throatAreaM2 * v.UpdraftVelocityMps;

        if (surgeRequested || (v.UpdraftVelocityMps > StallFeatherThresholdMps && (microTickIndex % 45UL) == 0UL))
        {
            EmitEvent(
                microTickIndex,
                v.VaneId,
                v.Position + new Vector3(0.0f, 2.5f, 0.0f),
                v.UpdraftVelocityMps,
                v.AngularVelocityRadPerSec,
                v.ChimneyFloorTempK,
                BasaltUpdraftVaneEventKind.DraftSurge);
        }
    }

    private void StepSailVanesAndFeathering(ref BasaltUpdraftVaneNode v, ulong microTickIndex)
    {
        float targetFeather01;
        if (v.GovernorMode == BasaltVaneGovernorMode.StallFeathered)
        {
            targetFeather01 = 1.0f;
        }
        else if (v.GovernorMode == BasaltVaneGovernorMode.LoomOverdrive)
        {
            targetFeather01 = v.UpdraftVelocityMps > StallFeatherThresholdMps * 1.35f ? 0.55f : 0.0f;
        }
        else
        {
            // Automatic centrifugal & gust-pressure stall-feathering above StallFeatherThresholdMps
            float gustExcess = MathF.Max(0.0f, v.UpdraftVelocityMps - StallFeatherThresholdMps);
            float omegaExcess = MathF.Max(0.0f, v.AngularVelocityRadPerSec - (v.TargetMaxAngularVelRadPerSec * 1.06f));
            targetFeather01 = Math.Clamp((gustExcess * 0.18f) + (omegaExcess * 0.24f), 0.0f, 0.96f);
        }

        byte prevFeathered = v.IsStallFeathered;
        v.FeatherAngle01 += (targetFeather01 - v.FeatherAngle01) * 0.16f;
        v.IsStallFeathered = v.FeatherAngle01 >= 0.35f ? (byte)1 : (byte)0;
        v.VanePitchRad = 0.22f + (v.FeatherAngle01 * 1.08f);

        if (prevFeathered == 0 && v.IsStallFeathered != 0)
        {
            EmitEvent(
                microTickIndex,
                v.VaneId,
                v.Position + new Vector3(0.0f, 2.2f, 0.0f),
                v.FeatherAngle01,
                v.AngularVelocityRadPerSec,
                v.ChimneyTopTempK,
                BasaltUpdraftVaneEventKind.VaneStallFeathered);
        }

        if (v.UpdraftVelocityMps <= 0.15f)
        {
            v.TipSpeedRatio = 0.0f;
            v.AerodynamicTorqueNm = 0.0f;
            return;
        }

        float tipSpeed = v.AngularVelocityRadPerSec * v.RotorRadiusMeters;
        v.TipSpeedRatio = tipSpeed / MathF.Max(0.25f, v.UpdraftVelocityMps);

        // Vertical-axis helical sail power curve peaks near TSR ~0.75 and tapers cleanly as sails approach wind speed
        float tsrPenalty = Math.Clamp(1.18f - (0.34f * v.TipSpeedRatio), 0.08f, 1.15f);
        float sailCaptureCoeff = 0.44f * tsrPenalty * (1.0f - (0.86f * v.FeatherAngle01));
        float dynamicPressurePa = 0.5f * v.AirDensityKgM3 * v.UpdraftVelocityMps * v.UpdraftVelocityMps;
        v.AerodynamicTorqueNm = dynamicPressurePa * v.VaneSailAreaM2 * v.RotorRadiusMeters * sailCaptureCoeff;
    }

    private void StepFlywheelGovernorAndLoom(ref BasaltUpdraftVaneNode v, ulong microTickIndex)
    {
        float effectiveMaxOmega = v.GovernorMode == BasaltVaneGovernorMode.LoomOverdrive
            ? v.TargetMaxAngularVelRadPerSec * 1.32f
            : v.TargetMaxAngularVelRadPerSec;

        float targetBrake01;
        if (v.GovernorMode == BasaltVaneGovernorMode.BrakeLocked)
        {
            targetBrake01 = 1.0f;
        }
        else if (v.GovernorMode == BasaltVaneGovernorMode.FreeSpin)
        {
            targetBrake01 = 0.0f;
        }
        else
        {
            float overspeed = MathF.Max(0.0f, v.AngularVelocityRadPerSec - effectiveMaxOmega);
            targetBrake01 = Math.Clamp(overspeed / 2.2f, 0.0f, 1.0f);
        }

        byte prevBrake = v.GovernorBrakeActive;
        v.GovernorBrakeEngagement01 += (targetBrake01 - v.GovernorBrakeEngagement01) * 0.25f;
        v.GovernorBrakeActive = v.GovernorBrakeEngagement01 >= 0.12f ? (byte)1 : (byte)0;

        if (prevBrake == 0 && v.GovernorBrakeActive != 0)
        {
            EmitEvent(
                microTickIndex,
                v.VaneId,
                v.Position + new Vector3(0.0f, 1.25f, 0.0f),
                v.GovernorBrakeEngagement01,
                v.AngularVelocityRadPerSec,
                v.BrakeShoeHeatK,
                v.GovernorMode == BasaltVaneGovernorMode.BrakeLocked
                    ? BasaltUpdraftVaneEventKind.GovernorBrakeEngaged
                    : BasaltUpdraftVaneEventKind.FlywheelOverspeedClamp);
        }

        // Stone flywheel governor brake torque (coulomb friction against carved basalt rim)
        float baseBrakeTorqueNm = 260.0f + (v.FlywheelMassKg * 0.45f);
        float maxBrakeTorqueNm = v.GovernorMode == BasaltVaneGovernorMode.BrakeLocked
            ? MathF.Max(baseBrakeTorqueNm, v.AerodynamicTorqueNm + 950.0f)
            : baseBrakeTorqueNm;
        v.GovernorBrakeTorqueNm = v.AngularVelocityRadPerSec > 0.01f
            ? maxBrakeTorqueNm * v.GovernorBrakeEngagement01
            : 0.0f;

        // Bearing drag & aerodynamic damping
        v.BearingFrictionTorqueNm = 3.2f + (1.45f * v.AngularVelocityRadPerSec) + (0.09f * v.AngularVelocityRadPerSec * v.AngularVelocityRadPerSec);

        // Rune-loom shaft drive load
        bool loomActive = v.LoomEngaged != 0 && v.WeaveGrade != BasaltLoomWeaveGrade.None && v.AngularVelocityRadPerSec > 0.35f;
        if (loomActive)
        {
            v.LoomShaftRpm = (v.AngularVelocityRadPerSec * 60.0f / MathF.Tau) * v.LoomGearRatio;
            v.LoomTensionN = GetWeaveGradeTensionN(v.WeaveGrade);
            v.LoomDriveTorqueNm = (v.LoomTensionN * 0.14f) + (0.45f * v.AngularVelocityRadPerSec);
            v.LoomShuttleCadenceHz = Math.Clamp((v.LoomShaftRpm / 60.0f) * 0.85f, 0.0f, 12.0f);
        }
        else
        {
            v.LoomShaftRpm = 0.0f;
            v.LoomDriveTorqueNm = 0.0f;
            v.LoomShuttleCadenceHz = 0.0f;
        }

        // Net angular acceleration on stone flywheel + rotor inertia
        float totalResistTorqueNm = v.GovernorBrakeTorqueNm + v.BearingFrictionTorqueNm + v.LoomDriveTorqueNm;
        float netTorqueNm = v.AerodynamicTorqueNm - totalResistTorqueNm;
        float rotorInertia = v.FlywheelInertiaKgM2 + (v.VaneSailAreaM2 * 2.4f * v.RotorRadiusMeters * v.RotorRadiusMeters);
        float alphaRadPerSec2 = netTorqueNm / MathF.Max(20.0f, rotorInertia);

        v.AngularVelocityRadPerSec = Math.Clamp(
            v.AngularVelocityRadPerSec + (alphaRadPerSec2 * FixedDeltaTime),
            0.0f,
            MaxAngularVelocityRadPerSec);

        if (v.GovernorMode == BasaltVaneGovernorMode.BrakeLocked && v.AngularVelocityRadPerSec < 0.08f)
        {
            v.AngularVelocityRadPerSec = 0.0f;
        }

        // Re-sync loom shaft RPM & shuttle cadence with the post-integration rotor angular velocity
        if (loomActive && v.AngularVelocityRadPerSec > 0.35f)
        {
            v.LoomShaftRpm = (v.AngularVelocityRadPerSec * 60.0f / MathF.Tau) * v.LoomGearRatio;
            v.LoomShuttleCadenceHz = Math.Clamp((v.LoomShaftRpm / 60.0f) * 0.85f, 0.0f, 12.0f);
        }
        else if (!loomActive)
        {
            v.LoomShaftRpm = 0.0f;
            v.LoomShuttleCadenceHz = 0.0f;
        }

        v.RotorAngleRad = (v.RotorAngleRad + (v.AngularVelocityRadPerSec * FixedDeltaTime)) % MathF.Tau;
        v.FlywheelKineticEnergyJ = 0.5f * v.FlywheelInertiaKgM2 * v.AngularVelocityRadPerSec * v.AngularVelocityRadPerSec;
        v.ShaftPowerWatts = MathF.Max(0.0f, (v.AerodynamicTorqueNm - v.BearingFrictionTorqueNm) * v.AngularVelocityRadPerSec);

        // Brake shoe frictional heating & cooling
        float brakeHeatPowerW = v.GovernorBrakeTorqueNm * v.AngularVelocityRadPerSec;
        float brakeCoolW = (v.BrakeShoeHeatK - v.AmbientCavernTempK) * 18.0f;
        v.BrakeShoeHeatK = Math.Clamp(
            v.BrakeShoeHeatK + (((brakeHeatPowerW - brakeCoolW) * FixedDeltaTime) / 4200.0f),
            v.AmbientCavernTempK,
            780.0f);

        // Advance rune-loom cloth weaving
        if (loomActive && v.LoomShuttleCadenceHz > 0.1f)
        {
            float gradeSlowdown = GetWeaveGradeDifficulty(v.WeaveGrade);
            float metersPerSec = (v.LoomShuttleCadenceHz * 0.065f) / gradeSlowdown;
            float deltaMeters = metersPerSec * FixedDeltaTime;
            v.TotalBoltMetersWoven += deltaMeters;
            v.WeaveProgress01 += deltaMeters / BoltLengthMeters;

            if (v.WeaveProgress01 >= 1.0f)
            {
                v.WeaveProgress01 -= 1.0f;
                v.CompletedBoltsCount++;
                EmitEvent(
                    microTickIndex,
                    v.VaneId,
                    v.Position + new Vector3(1.65f, 1.15f, 0.0f),
                    BoltLengthMeters,
                    v.AngularVelocityRadPerSec,
                    v.AmbientCavernTempK,
                    BasaltUpdraftVaneEventKind.LoomBoltWoven);
            }
        }

        // Cavern wind-hum & gear-train acoustic output
        float speedNorm = Math.Clamp(v.AngularVelocityRadPerSec / MaxAngularVelocityRadPerSec, 0.0f, 1.0f);
        float draftNorm = Math.Clamp(v.UpdraftVelocityMps / 16.0f, 0.0f, 1.0f);
        v.AcousticPowerWatts = 0.002f * ((speedNorm * speedNorm) + (draftNorm * draftNorm * 0.8f));
        v.AcousticHumSplDb = v.AcousticPowerWatts > AcousticReferencePowerWatts
            ? Math.Clamp(10.0f * MathF.Log10(v.AcousticPowerWatts / AcousticReferencePowerWatts), 0.0f, 112.0f)
            : 0.0f;
    }

    private void StepActivePlumes(float dt)
    {
        for (int i = 0; i < _plumes.Length; i++)
        {
            ref BasaltUpdraftPlumeNode p = ref _plumes[i];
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
                p.Apex.Y + (p.UpwardVelocityMps * dt * (1.0f - (0.30f * life01))),
                p.Apex.Z);
            p.RadiusMeters += (0.28f + (0.22f * p.ThermalGlow01)) * dt;
            p.DraftDensity01 *= MathF.Exp(-0.78f * dt);
            p.PlumeTempK += (AmbientCavernTempK - p.PlumeTempK) * (0.55f * dt);
        }
    }

    private void SpawnUpdraftPlume(
        uint vaneId,
        Vector3 origin,
        float upwardVelMps,
        float draftDensity01,
        float thermalGlow01,
        float tempK,
        bool isSurge)
    {
        int slot = _plumeCursor;
        _plumeCursor = (_plumeCursor + 1) % MaxPlumes;
        _plumes[slot] = new BasaltUpdraftPlumeNode
        {
            SourceVaneId = vaneId,
            Origin = origin,
            Apex = origin + new Vector3(0.0f, 0.75f, 0.0f),
            RadiusMeters = isSurge ? 0.85f : 0.62f,
            UpwardVelocityMps = Math.Clamp(upwardVelMps, 0.9f, 9.5f),
            DraftDensity01 = Math.Clamp(draftDensity01, 0.1f, 1.0f),
            ThermalGlow01 = Math.Clamp(thermalGlow01, 0.05f, 1.0f),
            PlumeTempK = tempK,
            AgeSec = 0.0f,
            MaxLifeSec = isSurge ? 2.4f : 1.9f,
            IsSurgePlume = isSurge ? (byte)1 : (byte)0,
            IsActive = 1,
            Reserved = 0
        };
    }

    private void ClassifyOperationalState(ref BasaltUpdraftVaneNode v)
    {
        if (v.IsFloodedChoked != 0)
        {
            v.OperationalState = BasaltVaneOperationalState.WaterChoked;
        }
        else if (v.GovernorBrakeActive != 0)
        {
            v.OperationalState = BasaltVaneOperationalState.GovernorBraking;
        }
        else if (v.IsStallFeathered != 0)
        {
            v.OperationalState = BasaltVaneOperationalState.StallFeathered;
        }
        else if (v.UpdraftVelocityMps >= StallFeatherThresholdMps * 0.92f)
        {
            v.OperationalState = BasaltVaneOperationalState.ChimneySurging;
        }
        else if (v.IsWeaving)
        {
            v.OperationalState = BasaltVaneOperationalState.LoomWeaving;
        }
        else if (v.AngularVelocityRadPerSec >= 0.45f)
        {
            v.OperationalState = BasaltVaneOperationalState.DraftSpinning;
        }
        else
        {
            v.OperationalState = BasaltVaneOperationalState.CalmIdle;
        }
    }

    private void PublishSnapshot(ulong microTickIndex)
    {
        int activeCount = 0;
        int spinningCount = 0;
        int featheredCount = 0;
        int brakingCount = 0;
        int weavingCount = 0;
        uint totalBolts = 0u;
        float sumUpdraft = 0.0f;
        float peakUpdraft = 0.0f;
        float sumOmega = 0.0f;
        float totalPower = 0.0f;
        float totalEnergy = 0.0f;
        float totalMeters = 0.0f;
        float peakSpl = 0.0f;
        int totalVoxels = 0;

        for (int i = 0; i < _vaneCount; i++)
        {
            ref readonly BasaltUpdraftVaneNode v = ref _vanes[i];
            if (v.IsActive == 0) continue;

            activeCount++;
            if (v.AngularVelocityRadPerSec >= 0.45f) spinningCount++;
            if (v.IsStallFeathered != 0) featheredCount++;
            if (v.GovernorBrakeActive != 0) brakingCount++;
            if (v.IsWeaving) weavingCount++;

            totalBolts += v.CompletedBoltsCount;
            sumUpdraft += v.UpdraftVelocityMps;
            if (v.UpdraftVelocityMps > peakUpdraft) peakUpdraft = v.UpdraftVelocityMps;
            sumOmega += v.AngularVelocityRadPerSec;
            totalPower += v.ShaftPowerWatts;
            totalEnergy += v.FlywheelKineticEnergyJ;
            totalMeters += v.TotalBoltMetersWoven;
            if (v.AcousticHumSplDb > peakSpl) peakSpl = v.AcousticHumSplDb;
            totalVoxels += v.CoupledVoxelsCount;
        }

        int activePlumes = 0;
        for (int p = 0; p < _plumes.Length; p++)
        {
            if (_plumes[p].IsActive != 0) activePlumes++;
        }

        _latestFrame = new BasaltUpdraftVaneSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveVaneCount = activeCount,
            SpinningVaneCount = spinningCount,
            FeatheredVaneCount = featheredCount,
            BrakingVaneCount = brakingCount,
            WeavingLoomCount = weavingCount,
            ActivePlumeCount = activePlumes,
            EventCount = _eventCount,
            TotalCompletedBolts = totalBolts,
            MeanUpdraftVelocityMps = activeCount > 0 ? sumUpdraft / activeCount : 0.0f,
            PeakUpdraftVelocityMps = peakUpdraft,
            MeanAngularVelocityRadPerSec = activeCount > 0 ? sumOmega / activeCount : 0.0f,
            TotalShaftPowerWatts = totalPower,
            TotalFlywheelEnergyJ = totalEnergy,
            TotalBoltMetersWoven = totalMeters,
            PeakAcousticSplDb = peakSpl,
            CoupledVoxelsStepped = totalVoxels
        };

        BasaltUpdraftVaneSnapshot target = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        target.CopyFrom(
            in _latestFrame,
            _vanes.AsSpan(0, _vaneCount),
            _plumes,
            _events.AsSpan(0, _eventCount));
        _snapshotBuffer.Publish(target);
    }

    private int FindVaneIndex(uint vaneId)
    {
        for (int i = 0; i < _vaneCount; i++)
        {
            if (_vanes[i].IsActive != 0 && _vanes[i].VaneId == vaneId)
            {
                return i;
            }
        }
        return -1;
    }

    private void EmitEvent(
        ulong microTickIndex,
        uint vaneId,
        Vector3 worldPos,
        float magnitude,
        float angularVelRadPerSec,
        float tempK,
        BasaltUpdraftVaneEventKind kind)
    {
        if (_eventCount >= MaxEvents) return;
        _events[_eventCount++] = new BasaltUpdraftVaneEvent
        {
            MicroTickIndex = microTickIndex,
            VaneId = vaneId,
            WorldPosition = worldPos,
            Magnitude = magnitude,
            AngularVelocityRadPerSec = angularVelRadPerSec,
            TempK = tempK,
            Kind = kind,
            Reserved = 0
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetWeaveGradeTensionN(BasaltLoomWeaveGrade grade) => grade switch
    {
        BasaltLoomWeaveGrade.CaveSilk => 68.0f,
        BasaltLoomWeaveGrade.AshenLinen => 84.0f,
        BasaltLoomWeaveGrade.RunethreadBrocade => 112.0f,
        BasaltLoomWeaveGrade.DwarvenSackcloth => 96.0f,
        BasaltLoomWeaveGrade.GossamerMithril => 145.0f,
        _ => 0.0f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetWeaveGradeDifficulty(BasaltLoomWeaveGrade grade) => grade switch
    {
        BasaltLoomWeaveGrade.CaveSilk => 0.90f,
        BasaltLoomWeaveGrade.AshenLinen => 1.00f,
        BasaltLoomWeaveGrade.RunethreadBrocade => 1.35f,
        BasaltLoomWeaveGrade.DwarvenSackcloth => 0.80f,
        BasaltLoomWeaveGrade.GossamerMithril => 1.65f,
        _ => 1.0f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
