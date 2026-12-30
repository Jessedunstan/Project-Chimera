using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Mechanical drive discipline for a dwarven <see cref="MithrilBellowsPumpNode"/>.
/// </summary>
public enum MithrilBellowsDriveMode : byte
{
    Dormant = 0,
    WaterwheelBeam = 1,
    RunicCounterweight = 2,
    RunawaySurge = 3,
    SiltScourFlush = 4
}

/// <summary>
/// Observed hydraulic, clack-valve, and air-vessel surge state of a <see cref="MithrilBellowsPumpNode"/>.
/// </summary>
public enum MithrilBellowsOperationalState : byte
{
    Idle = 0,
    SuctionStroke = 1,
    DischargeStroke = 2,
    AirVesselCushioned = 3,
    SiltFouled = 4,
    CavitationStarved = 5,
    OverHeadStalled = 6
}

/// <summary>
/// Leather-and-mithril bellows membrane and clack-flap gasket grade.
/// </summary>
public enum MithrilBellowsSealGrade : byte
{
    OiledOxHide = 0,
    TallowWyrmHide = 1,
    MithrilGasketed = 2,
    RuneBoundVellum = 3
}

/// <summary>
/// Unmanaged dewatering discharge spout plume and air-vessel relief mist emitted by an active pump.
/// Pure C#, 4-byte packed for zero-GC snapshot transport.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MithrilBellowsDischargePlume
{
    public uint PumpId;
    public Vector3 SpoutOrigin;
    public Vector3 PlumeApex;
    public float DischargeFlowLps;
    public float SiltTurbidity01;
    public float AirVesselMist01;
    public float JetVelocityMps;
    public float RadiusMeters;
    public byte IsActive;
    public byte IsSurgeSpill;
    public ushort Reserved;
}

/// <summary>
/// Unmanaged hydraulic water-hammer / clack-slam / silt-fouling surge event emitted by <see cref="MithrilBellowsPumpEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MithrilBellowsSurgeEvent
{
    public uint PumpId;
    public Vector3 WorldPosition;
    public float PeakPressureKPa;
    public float WaterHammerIndex01;
    public float ClackSlamImpulse;
    public ulong MicroTickIndex;
    public byte IsAirVesselUndercharged;
    public byte IsSiltFouled;
    public ushort Reserved;
}

/// <summary>
/// Unmanaged dwarven Double-Acting Mithril-and-Leather Bellows Dewatering Pump state.
/// Models counterweight walking-beam kinematics, double-acting phase-opposed bellows chambers,
/// four hinged clack-valve check flaps, deep-shaft hydrostatic head, sump-silt suction fouling,
/// and polytropic air-vessel surge cushioning with zero steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MithrilBellowsPumpNode
{
    public uint PumpId;
    public Vector3 Position;
    public float FacingYawRad;

    // Shaft intake & surface discharge geometry (M2 deep-shaft head)
    public Vector3 SumpIntakePos;
    public Vector3 DischargeSpoutPos;
    public float StaticHeadMeters;
    public float StaticHeadKPa;
    public float FrictionLossKPa;
    public float DischargeManifoldPressureKPa;
    public float MaxHeadCapacityKPa;

    // M1: Counterweight walking-beam & double-acting leather-mithril bellows
    public float DrivePower01;
    public float CounterweightMassKg;
    public float WalkingBeamAngleRad;
    public float WalkingBeamAngularVelRadPerSec;
    public float DriveTorqueNm;
    public float RequiredLiftTorqueNm;
    public float UpperChamberVolume01;
    public float LowerChamberVolume01;
    public float BellowsCompression01;
    public float SealIntegrity01;
    public float BellowsFlexCycles;

    // M1: Four hinged clack-valve check flaps & silt-induced seating leakage
    public float SuctionUpperClack01;
    public float SuctionLowerClack01;
    public float DischargeUpperClack01;
    public float DischargeLowerClack01;
    public float ClackSlamImpulse;
    public float ClackLeakage01;

    // M2: Sump-silt suction fouling & hydrology reservoir
    public float SumpWaterDepth01;
    public float SumpSiltDensity01;
    public float SumpSiltFouling01;
    public float SuctionConductance01;
    public float ScourFlushCooldownSec;
    public float TotalSiltScouredKg;

    // M2: Air-vessel surge cushioning (polytropic P * V^gamma = const)
    public float AirVesselGasFraction01;
    public float AirVesselPrechargeKPa;
    public float AirVesselPressureKPa;
    public float PeakSurgePressureKPa;
    public float SurgeDampingRatio01;
    public float WaterHammerIndex01;

    // Dewatering throughput & cumulative telemetry
    public float InstantPulseFlowLps;
    public float SmoothedDischargeFlowLps;
    public float VolumetricEfficiency01;
    public float TotalWaterDewateredM3;
    public float SubTickWaterRemainderLiters;

    // Coupled environment tracking
    public int CoupledVoxelsCount;
    public MithrilBellowsDriveMode DriveMode;
    public MithrilBellowsOperationalState OperationalState;
    public MithrilBellowsSealGrade SealGrade;
    public byte HasHydrologySumpLink;
    public byte HasVoxelSumpWater;
    public byte IsScourFlushing;
    public byte IsActive;

    /// <summary>True when the walking beam is actively stroking and delivering net dewatering flow.</summary>
    public readonly bool IsActivelyDewatering =>
        IsActive != 0 && SmoothedDischargeFlowLps > 0.25f && OperationalState != MithrilBellowsOperationalState.OverHeadStalled;

    /// <summary>True when air-vessel pressure spikes exceed safe cushioning damping.</summary>
    public readonly bool IsExperiencingWaterHammer =>
        IsActive != 0 && WaterHammerIndex01 >= 0.42f;
}

/// <summary>
/// Unmanaged aggregate frame summary emitted once per 60 Hz micro-tick by <see cref="MithrilBellowsPumpEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MithrilBellowsPumpSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActivePumpCount;
    public int PumpingCount;
    public int CushionedCount;
    public int SiltFouledCount;
    public int StalledCount;
    public int SurgeEventCount;
    public int ActivePlumeCount;
    public float MeanHeadPressureKPa;
    public float MeanAirVesselPressureKPa;
    public float MeanSiltFouling01;
    public float TotalDischargeFlowLps;
    public float TotalWaterDewateredM3;
    public float TotalSiltScouredKg;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type snapshot exchanged lock-free through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class MithrilBellowsPumpSnapshot
{
    public bool Initialized;
    public MithrilBellowsPumpSnapshotFrame Frame;
    public readonly MithrilBellowsPumpNode[] Pumps =
        new MithrilBellowsPumpNode[MithrilBellowsPumpEngine.MaxPumps];
    public readonly MithrilBellowsDischargePlume[] Plumes =
        new MithrilBellowsDischargePlume[MithrilBellowsPumpEngine.MaxDischargePlumes];
    public int PumpCount;
    public int PlumeCount;

    public void CopyFrom(
        in MithrilBellowsPumpSnapshotFrame frame,
        ReadOnlySpan<MithrilBellowsPumpNode> sourcePumps,
        ReadOnlySpan<MithrilBellowsDischargePlume> sourcePlumes)
    {
        Initialized = true;
        Frame = frame;

        int pCount = Math.Min(sourcePumps.Length, Pumps.Length);
        sourcePumps.Slice(0, pCount).CopyTo(Pumps);
        PumpCount = pCount;

        int plCount = Math.Min(sourcePlumes.Length, Plumes.Length);
        sourcePlumes.Slice(0, plCount).CopyTo(Plumes);
        PlumeCount = plCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Mithril-and-Leather Bellows Dewatering Pump engine.
/// Simulates double-acting bellows chambers, hinged clack-valve check flaps, counterweight walking-beam
/// mechanics, deep-shaft hydrostatic lift head, sump-silt suction fouling, and polytropic air-vessel
/// surge cushioning coupled to <see cref="VoxelWorld"/>, <see cref="DfPressurizedHydrologyEngine"/>,
/// <see cref="UnifiedPotentialField"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class MithrilBellowsPumpEngine
{
    public const int MaxPumps = 16;
    public const int MaxDischargePlumes = 16;
    public const int MaxSurgeEvents = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float WaterDensityKgM3 = 1000.0f;
    public const float GravityMps2 = 9.81f;
    public const float StandardAtmKPa = 101.325f;
    public const float PolytropicAirGamma = 1.4f;
    public const float MaxBeamStrokeRad = 0.42f;
    public const float MaxBeamAngularVelRadPerSec = 3.6f;
    public const float ChamberSweepLiters = 46.0f;
    public const float MinCounterweightKg = 120.0f;
    public const float MaxCounterweightKg = 2400.0f;
    public const float DefaultAirPrechargeKPa = 240.0f;
    public const float MaxAirVesselPressureKPa = 1450.0f;

    private const byte FluxSourcePillarId = 24;

    private readonly MithrilBellowsPumpNode[] _pumps = new MithrilBellowsPumpNode[MaxPumps];
    private readonly MithrilBellowsDischargePlume[] _plumes = new MithrilBellowsDischargePlume[MaxDischargePlumes];
    private readonly MithrilBellowsSurgeEvent[] _surgeEvents = new MithrilBellowsSurgeEvent[MaxSurgeEvents];

    private int _pumpCount;
    private int _plumeCount;
    private int _surgeEventCount;
    private uint _nextPumpId = 1u;
    private MithrilBellowsPumpSnapshotFrame _latestFrame;

    private readonly MithrilBellowsPumpSnapshot _backBufferA = new();
    private readonly MithrilBellowsPumpSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<MithrilBellowsPumpSnapshot> _snapshotBuffer;
    private bool _useBufferA = false;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private DfPressurizedHydrologyEngine? _hydrology;
    private int _hydrologyOffsetX;
    private int _hydrologyOffsetY;
    private int _hydrologyOffsetZ;

    public MithrilBellowsPumpEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<MithrilBellowsPumpSnapshot>(_backBufferA);
    }

    public int PumpCount => _pumpCount;
    public int PlumeCount => _plumeCount;
    public int SurgeEventCount => _surgeEventCount;
    public ref readonly MithrilBellowsPumpSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<MithrilBellowsPumpNode> Pumps => _pumps.AsSpan(0, _pumpCount);
    public ReadOnlySpan<MithrilBellowsDischargePlume> Plumes => _plumes.AsSpan(0, _plumeCount);
    public DoubleBufferedSnapshot<MithrilBellowsPumpSnapshot> SnapshotBuffer => _snapshotBuffer;

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void AttachHydrology(
        DfPressurizedHydrologyEngine? hydrology,
        int offsetX = 0,
        int offsetY = 0,
        int offsetZ = 0)
    {
        _hydrology = hydrology;
        _hydrologyOffsetX = offsetX;
        _hydrologyOffsetY = offsetY;
        _hydrologyOffsetZ = offsetZ;
    }

    public void Reset()
    {
        Array.Clear(_pumps, 0, _pumps.Length);
        Array.Clear(_plumes, 0, _plumes.Length);
        Array.Clear(_surgeEvents, 0, _surgeEvents.Length);
        _pumpCount = 0;
        _plumeCount = 0;
        _surgeEventCount = 0;
        _nextPumpId = 1u;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<MithrilBellowsPumpNode>.Empty,
            ReadOnlySpan<MithrilBellowsDischargePlume>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<MithrilBellowsPumpNode>.Empty,
            ReadOnlySpan<MithrilBellowsDischargePlume>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterPump(
        Vector3 position,
        float facingYawRad = 0.0f,
        float shaftDepthMeters = 14.0f,
        float drivePower01 = 0.78f,
        float counterweightMassKg = 680.0f,
        float airPrechargeKPa = DefaultAirPrechargeKPa,
        MithrilBellowsSealGrade sealGrade = MithrilBellowsSealGrade.MithrilGasketed,
        MithrilBellowsDriveMode driveMode = MithrilBellowsDriveMode.WaterwheelBeam)
    {
        if (!IsFiniteVector(position) || _pumpCount >= MaxPumps) return 0u;

        float safeYaw = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f;
        float safeDepth = float.IsFinite(shaftDepthMeters) ? Math.Clamp(shaftDepthMeters, 1.5f, 96.0f) : 14.0f;
        float safeDrive = float.IsFinite(drivePower01) ? Math.Clamp(drivePower01, 0.0f, 1.0f) : 0.78f;
        float safeCounterweight = float.IsFinite(counterweightMassKg)
            ? Math.Clamp(counterweightMassKg, MinCounterweightKg, MaxCounterweightKg)
            : 680.0f;
        float safePrecharge = float.IsFinite(airPrechargeKPa)
            ? Math.Clamp(airPrechargeKPa, StandardAtmKPa, 720.0f)
            : DefaultAirPrechargeKPa;

        GetOrientedOffsets(safeYaw, out float fwdX, out float fwdZ);
        Vector3 sumpPos = position + new Vector3(-fwdX * 1.15f, -safeDepth, -fwdZ * 1.15f);
        Vector3 spoutPos = position + new Vector3(fwdX * 1.35f, 1.55f, fwdZ * 1.35f);
        float staticHeadM = MathF.Max(0.5f, spoutPos.Y - sumpPos.Y);
        float staticHeadKPa = (WaterDensityKgM3 * GravityMps2 * staticHeadM) * 0.001f;
        float maxHeadCapKPa = GetSealMaxHeadKPa(sealGrade) + (safeCounterweight * 0.24f);

        uint id = _nextPumpId++;
        ref MithrilBellowsPumpNode node = ref _pumps[_pumpCount++];
        node = new MithrilBellowsPumpNode
        {
            PumpId = id,
            Position = position,
            FacingYawRad = safeYaw,
            SumpIntakePos = sumpPos,
            DischargeSpoutPos = spoutPos,
            StaticHeadMeters = staticHeadM,
            StaticHeadKPa = staticHeadKPa,
            FrictionLossKPa = 4.0f,
            DischargeManifoldPressureKPa = StandardAtmKPa + staticHeadKPa,
            MaxHeadCapacityKPa = maxHeadCapKPa,

            DrivePower01 = safeDrive,
            CounterweightMassKg = safeCounterweight,
            WalkingBeamAngleRad = 0.08f,
            WalkingBeamAngularVelRadPerSec = driveMode == MithrilBellowsDriveMode.Dormant ? 0.0f : 1.1f * safeDrive,
            DriveTorqueNm = 0.0f,
            RequiredLiftTorqueNm = 0.0f,
            UpperChamberVolume01 = 0.60f,
            LowerChamberVolume01 = 0.40f,
            BellowsCompression01 = 0.50f,
            SealIntegrity01 = 1.0f,
            BellowsFlexCycles = 0.0f,

            SuctionUpperClack01 = 0.0f,
            SuctionLowerClack01 = 0.35f,
            DischargeUpperClack01 = 0.35f,
            DischargeLowerClack01 = 0.0f,
            ClackSlamImpulse = 0.0f,
            ClackLeakage01 = 0.02f,

            SumpWaterDepth01 = 0.82f,
            SumpSiltDensity01 = 0.14f,
            SumpSiltFouling01 = 0.04f,
            SuctionConductance01 = 0.96f,
            ScourFlushCooldownSec = 0.0f,
            TotalSiltScouredKg = 0.0f,

            AirVesselGasFraction01 = 0.56f,
            AirVesselPrechargeKPa = safePrecharge,
            AirVesselPressureKPa = safePrecharge,
            PeakSurgePressureKPa = safePrecharge,
            SurgeDampingRatio01 = 0.82f,
            WaterHammerIndex01 = 0.04f,

            InstantPulseFlowLps = 0.0f,
            SmoothedDischargeFlowLps = 0.0f,
            VolumetricEfficiency01 = 0.94f,
            TotalWaterDewateredM3 = 0.0f,
            SubTickWaterRemainderLiters = 0.0f,

            CoupledVoxelsCount = 0,
            DriveMode = driveMode,
            OperationalState = driveMode == MithrilBellowsDriveMode.Dormant
                ? MithrilBellowsOperationalState.Idle
                : MithrilBellowsOperationalState.AirVesselCushioned,
            SealGrade = sealGrade,
            HasHydrologySumpLink = 0,
            HasVoxelSumpWater = 1,
            IsScourFlushing = 0,
            IsActive = 1
        };

        return id;
    }

    public bool TryGetPump(uint pumpId, out MithrilBellowsPumpNode pump)
    {
        for (int i = 0; i < _pumpCount; i++)
        {
            if (_pumps[i].IsActive != 0 && _pumps[i].PumpId == pumpId)
            {
                pump = _pumps[i];
                return true;
            }
        }

        pump = default;
        return false;
    }

    public bool SetDriveMode(uint pumpId, MithrilBellowsDriveMode mode)
    {
        int idx = FindPumpIndex(pumpId);
        if (idx < 0) return false;

        _pumps[idx].DriveMode = mode;
        _pumps[idx].IsScourFlushing = mode == MithrilBellowsDriveMode.SiltScourFlush ? (byte)1 : (byte)0;
        return true;
    }

    public bool SetDrivePower(uint pumpId, float drivePower01)
    {
        if (!float.IsFinite(drivePower01)) return false;
        int idx = FindPumpIndex(pumpId);
        if (idx < 0) return false;

        _pumps[idx].DrivePower01 = Math.Clamp(drivePower01, 0.0f, 1.0f);
        return true;
    }

    public bool SetCounterweightMass(uint pumpId, float massKg)
    {
        if (!float.IsFinite(massKg)) return false;
        int idx = FindPumpIndex(pumpId);
        if (idx < 0) return false;

        ref MithrilBellowsPumpNode p = ref _pumps[idx];
        p.CounterweightMassKg = Math.Clamp(massKg, MinCounterweightKg, MaxCounterweightKg);
        p.MaxHeadCapacityKPa = GetSealMaxHeadKPa(p.SealGrade) + (p.CounterweightMassKg * 0.24f);
        return true;
    }

    public bool SetDischargeElevation(uint pumpId, float shaftDepthMeters)
    {
        if (!float.IsFinite(shaftDepthMeters)) return false;
        int idx = FindPumpIndex(pumpId);
        if (idx < 0) return false;

        ref MithrilBellowsPumpNode p = ref _pumps[idx];
        float safeDepth = Math.Clamp(shaftDepthMeters, 1.5f, 96.0f);
        GetOrientedOffsets(p.FacingYawRad, out float fwdX, out float fwdZ);
        p.SumpIntakePos = p.Position + new Vector3(-fwdX * 1.15f, -safeDepth, -fwdZ * 1.15f);
        p.StaticHeadMeters = MathF.Max(0.5f, p.DischargeSpoutPos.Y - p.SumpIntakePos.Y);
        p.StaticHeadKPa = (WaterDensityKgM3 * GravityMps2 * p.StaticHeadMeters) * 0.001f;
        return true;
    }

    public bool ReinflateAirVessel(uint pumpId, float targetPrechargeKPa = DefaultAirPrechargeKPa)
    {
        if (!float.IsFinite(targetPrechargeKPa)) return false;
        int idx = FindPumpIndex(pumpId);
        if (idx < 0) return false;

        ref MithrilBellowsPumpNode p = ref _pumps[idx];
        p.AirVesselPrechargeKPa = Math.Clamp(targetPrechargeKPa, StandardAtmKPa, 720.0f);
        p.AirVesselGasFraction01 = Math.Clamp(MathF.Max(p.AirVesselGasFraction01, 0.58f), 0.22f, 0.92f);
        p.AirVesselPressureKPa = MathF.Max(p.AirVesselPressureKPa, p.AirVesselPrechargeKPa);
        p.WaterHammerIndex01 *= 0.35f;
        return true;
    }

    public bool ScourFlushPump(uint pumpId)
    {
        int idx = FindPumpIndex(pumpId);
        if (idx < 0) return false;

        ref MithrilBellowsPumpNode p = ref _pumps[idx];
        float scoured = p.SumpSiltFouling01 * 18.0f;
        p.SumpSiltFouling01 = MathF.Max(0.0f, p.SumpSiltFouling01 - 0.78f);
        p.ClackLeakage01 = MathF.Max(0.01f, p.ClackLeakage01 * 0.25f);
        p.TotalSiltScouredKg += scoured;
        p.ScourFlushCooldownSec = 2.4f;
        p.IsScourFlushing = 1;
        p.DriveMode = MithrilBellowsDriveMode.SiltScourFlush;
        return true;
    }

    public bool SetSealGrade(uint pumpId, MithrilBellowsSealGrade grade)
    {
        int idx = FindPumpIndex(pumpId);
        if (idx < 0) return false;

        ref MithrilBellowsPumpNode p = ref _pumps[idx];
        p.SealGrade = grade;
        p.SealIntegrity01 = 1.0f;
        p.MaxHeadCapacityKPa = GetSealMaxHeadKPa(grade) + (p.CounterweightMassKg * 0.24f);
        return true;
    }

    public int DrainSurgeEvents(Span<MithrilBellowsSurgeEvent> destination)
    {
        int count = Math.Min(_surgeEventCount, destination.Length);
        if (count > 0)
        {
            _surgeEvents.AsSpan(0, count).CopyTo(destination);
        }

        _surgeEventCount = 0;
        return count;
    }

    public void UpdateSimulation(
        ulong tickIndex,
        float deltaTime,
        VoxelWorld? voxelWorld = null,
        DfPressurizedHydrologyEngine? hydrology = null,
        UnifiedPotentialField? unifiedField = null,
        CausalFluxBus? fluxBus = null,
        int hydrologyOffsetX = 0,
        int hydrologyOffsetY = 0,
        int hydrologyOffsetZ = 0)
    {
        // Law I: fixed 60 Hz deterministic tick cadence regardless of caller frame jitter
        _ = float.IsFinite(deltaTime) ? deltaTime : FixedDeltaTime;
        Step(tickIndex, voxelWorld, hydrology, unifiedField, fluxBus, hydrologyOffsetX, hydrologyOffsetY, hydrologyOffsetZ);
    }

    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld = null,
        DfPressurizedHydrologyEngine? hydrology = null,
        UnifiedPotentialField? unifiedField = null,
        CausalFluxBus? fluxBus = null,
        int hydrologyOffsetX = 0,
        int hydrologyOffsetY = 0,
        int hydrologyOffsetZ = 0)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;
        hydrology ??= _hydrology;
        if (hydrology != null && hydrology == _hydrology && hydrologyOffsetX == 0 && hydrologyOffsetY == 0 && hydrologyOffsetZ == 0)
        {
            hydrologyOffsetX = _hydrologyOffsetX;
            hydrologyOffsetY = _hydrologyOffsetY;
            hydrologyOffsetZ = _hydrologyOffsetZ;
        }

        Span<MithrilBellowsPumpNode> pumps = _pumps.AsSpan(0, _pumpCount);
        _plumeCount = 0;
        _surgeEventCount = 0;

        int activeCount = 0;
        int pumpingCount = 0;
        int cushionedCount = 0;
        int siltFouledCount = 0;
        int stalledCount = 0;
        float sumHeadKPa = 0.0f;
        float sumVesselKPa = 0.0f;
        float sumFouling01 = 0.0f;
        float totalFlowLps = 0.0f;
        float totalWaterM3 = 0.0f;
        float totalSiltScouredKg = 0.0f;
        int totalCoupledVoxels = 0;

        for (int i = 0; i < pumps.Length; i++)
        {
            ref MithrilBellowsPumpNode p = ref pumps[i];
            if (p.IsActive == 0) continue;
            activeCount++;

            // 1. Sample deep-shaft sump water & silt from VoxelWorld + DfPressurizedHydrologyEngine
            int sumpVx = (int)MathF.Floor(p.SumpIntakePos.X);
            int sumpVy = (int)MathF.Floor(p.SumpIntakePos.Y);
            int sumpVz = (int)MathF.Floor(p.SumpIntakePos.Z);
            int spoutVx = (int)MathF.Floor(p.DischargeSpoutPos.X);
            int spoutVy = (int)MathF.Floor(p.DischargeSpoutPos.Y);
            int spoutVz = (int)MathF.Floor(p.DischargeSpoutPos.Z);

            float sampledWaterDepth01 = p.SumpWaterDepth01;
            float sampledSilt01 = p.SumpSiltDensity01;
            float externalSumpHeadKPa = 0.0f;
            bool linkedHydro = false;
            bool hasVoxelWater = false;

            if (hydrology != null)
            {
                int hx = sumpVx - hydrologyOffsetX;
                int hy = sumpVy - hydrologyOffsetY;
                int hz = sumpVz - hydrologyOffsetZ;
                if (hydrology.TryGetCellSample(hx, hy, hz, out DfPressurizedFluidCell hCell))
                {
                    linkedHydro = true;
                    sampledWaterDepth01 = Math.Clamp(hCell.WaterDepth / 7.0f, 0.0f, 1.0f);
                    sampledSilt01 = Math.Clamp((hCell.MudSilt / 3.0f) * 0.65f + (hCell.SuspendedSilt / 7.0f) * 0.35f, 0.0f, 1.0f);
                    externalSumpHeadKPa = MathF.Max(0.0f, hCell.PressureHeadKPa);
                }
            }

            if (voxelWorld != null)
            {
                int waterHits = 0;
                int siltHits = 0;
                for (int sy = 0; sy <= 1; sy++)
                {
                    for (int s = 0; s < 5; s++)
                    {
                        GetSumpSampleOffset(s, out int ox, out int oz);
                        Voxel v = voxelWorld.GetVoxel(sumpVx + ox, sumpVy + sy, sumpVz + oz);
                        if (v.IsFluid && v.Material == MaterialId.LiquidWater)
                        {
                            waterHits += Math.Max(1, (int)v.FluidDepth1To7);
                            hasVoxelWater = true;
                        }
                        else if (v.Material == MaterialId.SoilSilt || v.Material == MaterialId.SoilClay || v.Material == MaterialId.SoilSand)
                        {
                            siltHits++;
                        }
                    }
                }

                if (hasVoxelWater)
                {
                    float voxelWater01 = Math.Clamp(waterHits / 28.0f, 0.10f, 1.0f);
                    sampledWaterDepth01 = linkedHydro
                        ? MathF.Max(sampledWaterDepth01, voxelWater01)
                        : voxelWater01;
                }

                if (siltHits > 0)
                {
                    sampledSilt01 = Math.Clamp(sampledSilt01 + (siltHits * 0.06f), 0.0f, 1.0f);
                }
            }
            else if (!linkedHydro)
            {
                // Standalone headless shaft sump replenishment when no VoxelWorld/Hydrology is attached
                sampledWaterDepth01 = Math.Clamp(p.SumpWaterDepth01 + (0.045f * FixedDeltaTime), 0.05f, 1.0f);
            }

            p.HasHydrologySumpLink = linkedHydro ? (byte)1 : (byte)0;
            p.HasVoxelSumpWater = hasVoxelWater ? (byte)1 : (byte)0;
            p.SumpWaterDepth01 = sampledWaterDepth01;
            p.SumpSiltDensity01 = sampledSilt01;

            // 2. Scour-flush cycle & sump-silt suction fouling dynamics (M2)
            if (p.ScourFlushCooldownSec > 0.0f)
            {
                p.ScourFlushCooldownSec = MathF.Max(0.0f, p.ScourFlushCooldownSec - FixedDeltaTime);
                float backflushScour = MathF.Min(p.SumpSiltFouling01, 0.42f * FixedDeltaTime);
                p.SumpSiltFouling01 = MathF.Max(0.0f, p.SumpSiltFouling01 - backflushScour);
                p.TotalSiltScouredKg += backflushScour * 18.0f;
                p.IsScourFlushing = 1;
                if (p.ScourFlushCooldownSec <= 0.001f && p.DriveMode == MithrilBellowsDriveMode.SiltScourFlush)
                {
                    p.DriveMode = MithrilBellowsDriveMode.WaterwheelBeam;
                    p.IsScourFlushing = 0;
                }
            }
            else
            {
                p.IsScourFlushing = 0;
            }

            // 3. Deep-shaft hydrostatic head & counterweight walking-beam torque balance (M1 + M2)
            p.StaticHeadMeters = MathF.Max(0.5f, p.DischargeSpoutPos.Y - p.SumpIntakePos.Y);
            float baseStaticKPa = (WaterDensityKgM3 * GravityMps2 * p.StaticHeadMeters) * 0.001f;
            p.StaticHeadKPa = MathF.Max(0.0f, baseStaticKPa - (externalSumpHeadKPa * 0.35f));

            float modeDriveMult = p.DriveMode switch
            {
                MithrilBellowsDriveMode.Dormant => 0.0f,
                MithrilBellowsDriveMode.RunicCounterweight => 1.24f,
                MithrilBellowsDriveMode.RunawaySurge => 1.55f,
                MithrilBellowsDriveMode.SiltScourFlush => 0.88f,
                _ => 1.0f
            };

            float sealMaxHeadKPa = GetSealMaxHeadKPa(p.SealGrade);
            p.MaxHeadCapacityKPa = sealMaxHeadKPa + (p.CounterweightMassKg * 0.24f);
            float headLoadRatio = p.StaticHeadKPa / MathF.Max(40.0f, p.MaxHeadCapacityKPa);

            float beamInputTorqueNm = p.DriveMode == MithrilBellowsDriveMode.Dormant
                ? 0.0f
                : (p.DrivePower01 * modeDriveMult * 1850.0f) + (p.CounterweightMassKg * 1.15f * MathF.Cos(p.WalkingBeamAngleRad));
            float resistTorqueNm = (p.StaticHeadKPa * 9.8f) + (p.SumpSiltFouling01 * 520.0f) + 180.0f;

            p.DriveTorqueNm = beamInputTorqueNm;
            p.RequiredLiftTorqueNm = resistTorqueNm;

            bool overHeadStalled = p.DriveMode != MithrilBellowsDriveMode.Dormant &&
                                   (headLoadRatio > 1.08f || (beamInputTorqueNm < resistTorqueNm * 0.72f && p.DrivePower01 > 0.01f));

            float prevAngularVel = p.WalkingBeamAngularVelRadPerSec;
            bool reversedAtStop = false;
            float impactSpeedRadPerSec = 0.0f;
            if (p.DriveMode == MithrilBellowsDriveMode.Dormant || p.DrivePower01 <= 0.01f || overHeadStalled)
            {
                p.WalkingBeamAngularVelRadPerSec *= 0.86f;
                if (MathF.Abs(p.WalkingBeamAngularVelRadPerSec) < 0.015f) p.WalkingBeamAngularVelRadPerSec = 0.0f;
            }
            else
            {
                float targetSpeedMag = MaxBeamAngularVelRadPerSec *
                                       Math.Clamp(p.DrivePower01 * modeDriveMult, 0.1f, 1.45f) *
                                       Math.Clamp(1.12f - (0.55f * headLoadRatio), 0.18f, 1.0f);

                if (p.WalkingBeamAngleRad >= MaxBeamStrokeRad && prevAngularVel >= 0.0f)
                {
                    reversedAtStop = true;
                    impactSpeedRadPerSec = MathF.Abs(prevAngularVel);
                    p.BellowsFlexCycles += 0.5f;
                    p.WalkingBeamAngularVelRadPerSec = -MathF.Max(impactSpeedRadPerSec * 0.55f, targetSpeedMag * 0.45f);
                }
                else if (p.WalkingBeamAngleRad <= -MaxBeamStrokeRad && prevAngularVel <= 0.0f)
                {
                    reversedAtStop = true;
                    impactSpeedRadPerSec = MathF.Abs(prevAngularVel);
                    p.BellowsFlexCycles += 0.5f;
                    p.WalkingBeamAngularVelRadPerSec = MathF.Max(impactSpeedRadPerSec * 0.55f, targetSpeedMag * 0.45f);
                }
                else
                {
                    float dir = prevAngularVel >= 0.0f ? 1.0f : -1.0f;
                    float desiredVel = dir * targetSpeedMag;
                    p.WalkingBeamAngularVelRadPerSec += (desiredVel - p.WalkingBeamAngularVelRadPerSec) * 0.22f;
                }
            }

            p.WalkingBeamAngleRad = Math.Clamp(
                p.WalkingBeamAngleRad + (p.WalkingBeamAngularVelRadPerSec * FixedDeltaTime),
                -MaxBeamStrokeRad,
                MaxBeamStrokeRad);

            // Double-acting phase-opposed bellows chamber volumes
            float normStroke = p.WalkingBeamAngleRad / MaxBeamStrokeRad; // [-1, +1]
            p.UpperChamberVolume01 = Math.Clamp(0.5f + (0.46f * normStroke), 0.04f, 0.96f);
            p.LowerChamberVolume01 = Math.Clamp(0.5f - (0.46f * normStroke), 0.04f, 0.96f);
            p.BellowsCompression01 = 0.5f + (0.5f * normStroke);

            // 4. Hinged clack-valve check flaps & silt-wedging leakage (M1 + M2)
            float strokeRate01 = Math.Clamp(MathF.Abs(p.WalkingBeamAngularVelRadPerSec) / MaxBeamAngularVelRadPerSec, 0.0f, 1.0f);
            bool upperCompressing = p.WalkingBeamAngularVelRadPerSec < -0.02f;
            bool lowerCompressing = p.WalkingBeamAngularVelRadPerSec > 0.02f;
            bool hasSuctionWater = p.SumpWaterDepth01 > 0.03f;

            // Silt accumulates on intake strainer & clack seats proportional to flow & silt density
            float siltFoulingGain = strokeRate01 * p.SumpSiltDensity01 * 0.038f * FixedDeltaTime;
            float selfCleanDecay = (1.0f - p.SumpSiltDensity01) * strokeRate01 * 0.008f * FixedDeltaTime;
            p.SumpSiltFouling01 = Math.Clamp(p.SumpSiltFouling01 + siltFoulingGain - selfCleanDecay, 0.0f, 0.96f);
            p.SuctionConductance01 = Math.Clamp(1.0f - (p.SumpSiltFouling01 * 0.85f), 0.08f, 1.0f);

            float sealLeakFloor = GetSealBaseLeakage(p.SealGrade);
            p.ClackLeakage01 = Math.Clamp(sealLeakFloor + (p.SumpSiltFouling01 * 0.42f) + ((1.0f - p.SealIntegrity01) * 0.30f), 0.01f, 0.85f);

            float targetSuctionUpper = (!upperCompressing && strokeRate01 > 0.03f && hasSuctionWater) ? strokeRate01 * p.SuctionConductance01 : 0.0f;
            float targetDischargeUpper = (upperCompressing && strokeRate01 > 0.03f && hasSuctionWater && !overHeadStalled) ? strokeRate01 : 0.0f;
            float targetSuctionLower = (!lowerCompressing && strokeRate01 > 0.03f && hasSuctionWater) ? strokeRate01 * p.SuctionConductance01 : 0.0f;
            float targetDischargeLower = (lowerCompressing && strokeRate01 > 0.03f && hasSuctionWater && !overHeadStalled) ? strokeRate01 : 0.0f;

            p.SuctionUpperClack01 += (targetSuctionUpper - p.SuctionUpperClack01) * 0.38f;
            p.DischargeUpperClack01 += (targetDischargeUpper - p.DischargeUpperClack01) * 0.38f;
            p.SuctionLowerClack01 += (targetSuctionLower - p.SuctionLowerClack01) * 0.38f;
            p.DischargeLowerClack01 += (targetDischargeLower - p.DischargeLowerClack01) * 0.38f;

            // Detect beam stroke reversal -> clack-valve slam impulse
            bool beamReversed = reversedAtStop ||
                                (prevAngularVel > 0.15f && p.WalkingBeamAngularVelRadPerSec <= 0.0f) ||
                                (prevAngularVel < -0.15f && p.WalkingBeamAngularVelRadPerSec >= 0.0f);
            float reversalSpeed01 = Math.Clamp(
                MathF.Max(impactSpeedRadPerSec, MathF.Abs(p.WalkingBeamAngularVelRadPerSec)) / MaxBeamAngularVelRadPerSec,
                0.0f,
                1.0f);
            float slamThisTick = beamReversed ? (reversalSpeed01 * (0.45f + 0.55f * (p.StaticHeadKPa / 200.0f))) : 0.0f;
            p.ClackSlamImpulse = MathF.Max(p.ClackSlamImpulse * 0.82f, slamThisTick);

            // 5. Instantaneous double-acting pulse flow & volumetric efficiency
            float displacedVolumeRateLps = (MathF.Abs(p.WalkingBeamAngularVelRadPerSec) / (2.0f * MaxBeamStrokeRad)) * ChamberSweepLiters;
            float suctionSupplyFactor = Math.Clamp(p.SumpWaterDepth01 * 2.2f, 0.0f, 1.0f) * p.SuctionConductance01;
            p.VolumetricEfficiency01 = Math.Clamp((1.0f - p.ClackLeakage01) * suctionSupplyFactor, 0.04f, 0.99f);

            float rawPulseLps = (overHeadStalled || p.IsScourFlushing != 0)
                ? 0.0f
                : displacedVolumeRateLps * p.VolumetricEfficiency01;
            p.InstantPulseFlowLps = rawPulseLps;

            // 6. Air-vessel polytropic surge cushioning (M2: P * V^gamma = const)
            float manifoldBackpressureKPa = StandardAtmKPa + p.StaticHeadKPa + (rawPulseLps * 0.65f);
            p.FrictionLossKPa = 1.8f + (rawPulseLps * 0.42f) + (p.SumpSiltFouling01 * 18.0f);
            p.DischargeManifoldPressureKPa = manifoldBackpressureKPa + p.FrictionLossKPa;

            // Air-vessel precharge slowly bleeds unless rune-bound; high precharge yields strong cushioning
            float prechargeLeak = p.SealGrade == MithrilBellowsSealGrade.RuneBoundVellum ? 0.004f : 0.035f;
            p.AirVesselPrechargeKPa = MathF.Max(StandardAtmKPa, p.AirVesselPrechargeKPa - (prechargeLeak * FixedDeltaTime));

            // Pulse inflow compresses the air cushion; smooth outflow expands it toward manifold
            float targetDischargeLps = p.AirVesselPressureKPa > manifoldBackpressureKPa
                ? MathF.Min(rawPulseLps * 1.08f + ((p.AirVesselPressureKPa - manifoldBackpressureKPa) * 0.12f), 320.0f)
                : rawPulseLps * 0.65f;

            float flowImbalanceLps = rawPulseLps - targetDischargeLps;
            p.AirVesselGasFraction01 = Math.Clamp(
                p.AirVesselGasFraction01 - (flowImbalanceLps * 0.0018f * FixedDeltaTime),
                0.14f,
                0.92f);

            // Polytropic pressure response: P = P0 * (V0 / V)^1.4
            float polytropicRatio = MathF.Pow(0.60f / MathF.Max(0.14f, p.AirVesselGasFraction01), PolytropicAirGamma);
            float vesselKPa = Math.Clamp(p.AirVesselPrechargeKPa * polytropicRatio, StandardAtmKPa, MaxAirVesselPressureKPa);
            float surgeSpikeKPa = slamThisTick * (1.0f - (p.AirVesselGasFraction01 * 0.65f)) * 92.0f;
            p.AirVesselPressureKPa = Math.Clamp(vesselKPa + surgeSpikeKPa, StandardAtmKPa, MaxAirVesselPressureKPa);
            p.PeakSurgePressureKPa = MathF.Max(p.PeakSurgePressureKPa * 0.992f, p.AirVesselPressureKPa);

            float cushionCapacity01 = Math.Clamp(
                (p.AirVesselGasFraction01 - 0.14f) / 0.56f * ((p.AirVesselPrechargeKPa - StandardAtmKPa) / 140.0f),
                0.08f,
                1.0f);
            p.SurgeDampingRatio01 = cushionCapacity01;

            // Smooth the pulsatile discharge according to air-vessel damping ratio
            float smoothAlpha = 0.06f + ((1.0f - p.SurgeDampingRatio01) * 0.34f);
            p.SmoothedDischargeFlowLps += (targetDischargeLps - p.SmoothedDischargeFlowLps) * smoothAlpha;

            float hammerRaw = (MathF.Abs(rawPulseLps - p.SmoothedDischargeFlowLps) / 28.0f) * (1.15f - p.SurgeDampingRatio01) +
                              (surgeSpikeKPa / 180.0f);
            p.WaterHammerIndex01 = Math.Clamp((p.WaterHammerIndex01 * 0.88f) + (hammerRaw * 0.35f), 0.0f, 1.0f);

            // Seal wear accelerates under runaway water-hammer or silt grit abrasion
            float wearRate = ((p.WaterHammerIndex01 * 0.004f) + (p.SumpSiltFouling01 * 0.002f)) * FixedDeltaTime;
            p.SealIntegrity01 = Math.Clamp(p.SealIntegrity01 - wearRate, 0.20f, 1.0f);

            // 7. Apply dewatering extraction & discharge to VoxelWorld + DfPressurizedHydrologyEngine + UnifiedPotentialField
            float stepWaterLiters = p.SmoothedDischargeFlowLps * FixedDeltaTime;
            p.TotalWaterDewateredM3 += stepWaterLiters * 0.001f;
            p.SubTickWaterRemainderLiters += stepWaterLiters;

            if (p.SubTickWaterRemainderLiters >= 24.0f)
            {
                p.SubTickWaterRemainderLiters -= 24.0f;

                if (hydrology != null)
                {
                    int hx = sumpVx - hydrologyOffsetX;
                    int hy = sumpVy - hydrologyOffsetY;
                    int hz = sumpVz - hydrologyOffsetZ;
                    if (hydrology.InBounds(hx, hy, hz))
                    {
                        ref DfPressurizedFluidCell sCell = ref hydrology.GetCell(hx, hy, hz);
                        if (sCell.WaterDepth > 0)
                        {
                            sCell.WaterDepth--;
                            p.CoupledVoxelsCount++;
                        }
                    }

                    int dx = spoutVx - hydrologyOffsetX;
                    int dy = spoutVy - hydrologyOffsetY;
                    int dz = spoutVz - hydrologyOffsetZ;
                    if (hydrology.InBounds(dx, dy, dz))
                    {
                        hydrology.AddWater(dx, dy, dz, 1);
                        p.CoupledVoxelsCount++;
                    }
                }

                if (voxelWorld != null)
                {
                    for (int s = 0; s < 5; s++)
                    {
                        GetSumpSampleOffset(s, out int ox, out int oz);
                        Voxel sumpVox = voxelWorld.GetVoxel(sumpVx + ox, sumpVy, sumpVz + oz);
                        if (sumpVox.IsFluid && sumpVox.Material == MaterialId.LiquidWater)
                        {
                            byte curDepth = sumpVox.FluidDepth1To7;
                            if (curDepth > 1)
                            {
                                voxelWorld.SetVoxel(
                                    sumpVx + ox, sumpVy, sumpVz + oz,
                                    Voxel.CreateFluid(MaterialId.LiquidWater, sumpVox.TemperatureK, 0, (byte)(curDepth - 1)));
                            }
                            else
                            {
                                voxelWorld.SetVoxel(sumpVx + ox, sumpVy, sumpVz + oz, Voxel.Air);
                            }

                            p.CoupledVoxelsCount++;
                            break;
                        }
                    }

                    Voxel spoutVox = voxelWorld.GetVoxel(spoutVx, spoutVy - 1, spoutVz);
                    if (spoutVox.IsAir && !spoutVox.IsArchitectural && !spoutVox.IsPlayerBuilt)
                    {
                        voxelWorld.SetVoxel(
                            spoutVx, spoutVy - 1, spoutVz,
                            Voxel.CreateFluid(MaterialId.LiquidWater, Voxel.StandardRoomTemperatureK, 0, 3));
                        p.CoupledVoxelsCount++;
                    }
                }
            }

            if (unifiedField != null && stepWaterLiters > 0.001f)
            {
                unifiedField.AddFluidMass(
                    spoutVx,
                    spoutVy,
                    spoutVz,
                    deltaWaterKg: stepWaterLiters,
                    deltaSiltKg: stepWaterLiters * p.SumpSiltDensity01 * 0.05f,
                    deltaSteamKg: 0.0f);

                if (p.WaterHammerIndex01 > 0.15f)
                {
                    unifiedField.AddElasticStress(
                        (int)MathF.Floor(p.Position.X),
                        (int)MathF.Floor(p.Position.Y),
                        (int)MathF.Floor(p.Position.Z),
                        p.WaterHammerIndex01 * 6200.0f,
                        0.0f,
                        p.ClackSlamImpulse * 2.0f);
                }
            }

            // 8. Emit CausalFluxBus pulses & Surge Events
            if (p.WaterHammerIndex01 >= 0.42f || (beamReversed && p.AirVesselPrechargeKPa < StandardAtmKPa + 35.0f))
            {
                if (_surgeEventCount < MaxSurgeEvents)
                {
                    _surgeEvents[_surgeEventCount++] = new MithrilBellowsSurgeEvent
                    {
                        PumpId = p.PumpId,
                        WorldPosition = p.Position,
                        PeakPressureKPa = p.AirVesselPressureKPa,
                        WaterHammerIndex01 = p.WaterHammerIndex01,
                        ClackSlamImpulse = p.ClackSlamImpulse,
                        MicroTickIndex = microTickIndex,
                        IsAirVesselUndercharged = p.AirVesselPrechargeKPa < StandardAtmKPa + 45.0f ? (byte)1 : (byte)0,
                        IsSiltFouled = p.SumpSiltFouling01 >= 0.55f ? (byte)1 : (byte)0,
                        Reserved = 0
                    };
                }
            }

            if (fluxBus != null && ((microTickIndex % 6UL) == 0UL || p.WaterHammerIndex01 >= 0.42f))
            {
                if (p.SmoothedDischargeFlowLps > 0.4f)
                {
                    float hydroMag = Math.Clamp(p.SmoothedDischargeFlowLps * 0.18f, 0.25f, 12.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        p.DischargeSpoutPos,
                        hydroMag,
                        10.0f + (0.25f * p.StaticHeadMeters),
                        microTickIndex,
                        CausalFluxKind.HydrologyPressure,
                        FluxSourcePillarId));
                }

                if (p.WaterHammerIndex01 >= 0.35f)
                {
                    float shockMag = Math.Clamp(p.WaterHammerIndex01 * 8.5f, 0.3f, 11.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        p.Position + new Vector3(0.0f, 1.2f, 0.0f),
                        shockMag,
                        9.0f,
                        microTickIndex,
                        CausalFluxKind.KineticShockwave,
                        FluxSourcePillarId));
                }
            }

            // 9. Classify operational state
            if (p.DriveMode == MithrilBellowsDriveMode.Dormant || p.DrivePower01 <= 0.01f)
            {
                p.OperationalState = MithrilBellowsOperationalState.Idle;
            }
            else if (overHeadStalled)
            {
                p.OperationalState = MithrilBellowsOperationalState.OverHeadStalled;
                stalledCount++;
            }
            else if (p.SumpWaterDepth01 <= 0.04f)
            {
                p.OperationalState = MithrilBellowsOperationalState.CavitationStarved;
            }
            else if (p.SumpSiltFouling01 >= 0.55f)
            {
                p.OperationalState = MithrilBellowsOperationalState.SiltFouled;
                siltFouledCount++;
            }
            else if (p.SurgeDampingRatio01 >= 0.45f && p.SmoothedDischargeFlowLps > 0.25f)
            {
                p.OperationalState = MithrilBellowsOperationalState.AirVesselCushioned;
                cushionedCount++;
            }
            else if (p.WalkingBeamAngularVelRadPerSec >= 0.0f)
            {
                p.OperationalState = MithrilBellowsOperationalState.SuctionStroke;
            }
            else
            {
                p.OperationalState = MithrilBellowsOperationalState.DischargeStroke;
            }

            if (p.IsActivelyDewatering) pumpingCount++;

            // 10. Emit discharge spout plume
            if (_plumeCount < MaxDischargePlumes && (p.SmoothedDischargeFlowLps > 0.25f || p.IsScourFlushing != 0))
            {
                float flow01 = Math.Clamp(p.SmoothedDischargeFlowLps / 35.0f, 0.0f, 1.0f);
                GetOrientedOffsets(p.FacingYawRad, out float fwdX, out float fwdZ);
                Vector3 apex = p.DischargeSpoutPos + new Vector3(fwdX * (0.65f + 1.45f * flow01), -0.95f, fwdZ * (0.65f + 1.45f * flow01));
                _plumes[_plumeCount++] = new MithrilBellowsDischargePlume
                {
                    PumpId = p.PumpId,
                    SpoutOrigin = p.DischargeSpoutPos,
                    PlumeApex = apex,
                    DischargeFlowLps = p.SmoothedDischargeFlowLps,
                    SiltTurbidity01 = Math.Clamp(p.SumpSiltDensity01 * 0.7f + (p.IsScourFlushing != 0 ? 0.55f : 0.0f), 0.0f, 1.0f),
                    AirVesselMist01 = Math.Clamp(p.WaterHammerIndex01 * 0.85f, 0.0f, 1.0f),
                    JetVelocityMps = 1.4f + (flow01 * 8.5f),
                    RadiusMeters = 0.16f + (0.28f * flow01),
                    IsActive = 1,
                    IsSurgeSpill = p.WaterHammerIndex01 >= 0.42f ? (byte)1 : (byte)0,
                    Reserved = 0
                };
            }

            sumHeadKPa += p.StaticHeadKPa;
            sumVesselKPa += p.AirVesselPressureKPa;
            sumFouling01 += p.SumpSiltFouling01;
            totalFlowLps += p.SmoothedDischargeFlowLps;
            totalWaterM3 += p.TotalWaterDewateredM3;
            totalSiltScouredKg += p.TotalSiltScouredKg;
            totalCoupledVoxels += p.CoupledVoxelsCount;
        }

        _latestFrame = new MithrilBellowsPumpSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActivePumpCount = activeCount,
            PumpingCount = pumpingCount,
            CushionedCount = cushionedCount,
            SiltFouledCount = siltFouledCount,
            StalledCount = stalledCount,
            SurgeEventCount = _surgeEventCount,
            ActivePlumeCount = _plumeCount,
            MeanHeadPressureKPa = activeCount > 0 ? sumHeadKPa / activeCount : 0.0f,
            MeanAirVesselPressureKPa = activeCount > 0 ? sumVesselKPa / activeCount : StandardAtmKPa,
            MeanSiltFouling01 = activeCount > 0 ? sumFouling01 / activeCount : 0.0f,
            TotalDischargeFlowLps = totalFlowLps,
            TotalWaterDewateredM3 = totalWaterM3,
            TotalSiltScouredKg = totalSiltScouredKg,
            CoupledVoxelsStepped = totalCoupledVoxels
        };

        MithrilBellowsPumpSnapshot targetSnapshot = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        targetSnapshot.CopyFrom(
            in _latestFrame,
            _pumps.AsSpan(0, _pumpCount),
            _plumes.AsSpan(0, _plumeCount));
        _snapshotBuffer.Publish(targetSnapshot);
    }

    public void CaptureSnapshot(MithrilBellowsPumpSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _pumps.AsSpan(0, _pumpCount),
            _plumes.AsSpan(0, _plumeCount));
    }

    private int FindPumpIndex(uint pumpId)
    {
        for (int i = 0; i < _pumpCount; i++)
        {
            if (_pumps[i].IsActive != 0 && _pumps[i].PumpId == pumpId) return i;
        }
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetSealMaxHeadKPa(MithrilBellowsSealGrade grade) => grade switch
    {
        MithrilBellowsSealGrade.OiledOxHide => 140.0f,
        MithrilBellowsSealGrade.TallowWyrmHide => 230.0f,
        MithrilBellowsSealGrade.MithrilGasketed => 340.0f,
        MithrilBellowsSealGrade.RuneBoundVellum => 520.0f,
        _ => 180.0f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetSealBaseLeakage(MithrilBellowsSealGrade grade) => grade switch
    {
        MithrilBellowsSealGrade.OiledOxHide => 0.08f,
        MithrilBellowsSealGrade.TallowWyrmHide => 0.045f,
        MithrilBellowsSealGrade.MithrilGasketed => 0.02f,
        MithrilBellowsSealGrade.RuneBoundVellum => 0.008f,
        _ => 0.04f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetOrientedOffsets(float yawRad, out float fwdX, out float fwdZ)
    {
        fwdX = MathF.Sin(yawRad);
        fwdZ = MathF.Cos(yawRad);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetSumpSampleOffset(int slot, out int ox, out int oz)
    {
        switch (slot)
        {
            case 0: ox = 0; oz = 0; break;
            case 1: ox = 1; oz = 0; break;
            case 2: ox = -1; oz = 0; break;
            case 3: ox = 0; oz = 1; break;
            default: ox = 0; oz = -1; break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
