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
/// Operational hydraulic regime of a <see cref="MithrilAqueductSiphonNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum MithrilAqueductSiphonStatus : byte
{
    Dry = 0,
    AirLocked = 1,
    Priming = 2,
    Siphoning = 3,
    Cavitating = 4,
    SiltChoked = 5,
    BreachFlooding = 6
}

/// <summary>
/// Structural mithril aqueduct conduit profile governing crest span and hydraulic roughness.
/// </summary>
public enum MithrilAqueductConduitProfile : byte
{
    RunicVaultedArch = 0,
    DeepCrestSiphon = 1
}

/// <summary>
/// Unmanaged dwarven mithril aqueduct inverted U-bend siphon state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="MithrilAqueductSiphonEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MithrilAqueductSiphonNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 FlowDirection;
    public float SpanLengthMeters;
    public float CrestLiftMeters;
    public float ConduitRadiusMeters;
    public float WeirCrestElevationOffsetMeters;
    public float IntakeHeadMeters;
    public float OutletBackwaterMeters;
    public float DrivingHeadMeters;
    public float CrestAbsolutePressureKpa;
    public float AirLockFraction01;
    public float PrimingProgress01;
    public float CavitationVaporFraction01;
    public float CavitationBleedRateKgPerSec;
    public float WeirDischargeHeadMeters;
    public float FlowVelocityMps;
    public float MassFlowKgPerSec;
    public float TotalTransferredWaterKg;
    public float EntrainedSiltKg;
    public float DepositedSiltFraction01;
    public float ConduitIntegrity01;
    public float BreachFloodRateKgPerSec;
    public float TotalCavitationBledKg;
    public float TotalBreachVentedKg;
    public float BrineTempK;
    public uint CavitationBleedCount;
    public uint BreachEventCount;
    public int CoupledVoxelsSampled;
    public int CoupledDfCellsSampled;
    public MithrilAqueductSiphonStatus Status;
    public MithrilAqueductConduitProfile Profile;
    public byte IsActive;
    public byte RunicBleedValveOpen;
    public byte ManualPrimeRequested;
    public byte ManualFlushSiltRequested;
    public byte ManualBreachRequested;
    public byte ManualRepairRequested;

    /// <summary>Fluid temperature in Celsius.</summary>
    public readonly float BrineTempC => SimulationConstants.KelvinToCelsius(BrineTempK);

    /// <summary>True when the inverted U-bend crown is primed with continuous liquid column.</summary>
    public readonly bool IsPrimed =>
        AirLockFraction01 <= MithrilAqueductSiphonEngine.PrimedAirLockThreshold01 &&
        CavitationVaporFraction01 < MithrilAqueductSiphonEngine.VaporLockThreshold01;

    /// <summary>True when sub-atmospheric crest pressure is generating cavitation vapor.</summary>
    public readonly bool IsCavitating =>
        Status == MithrilAqueductSiphonStatus.Cavitating ||
        CavitationVaporFraction01 >= MithrilAqueductSiphonEngine.CavitationOnsetVapor01;

    /// <summary>True when the aqueduct conduit has breached and is flooding the cavern.</summary>
    public readonly bool IsBreached =>
        Status == MithrilAqueductSiphonStatus.BreachFlooding ||
        ConduitIntegrity01 < MithrilAqueductSiphonEngine.BreachIntegrityThreshold01;

    /// <summary>True when trapped crown air prevents siphon flow continuity.</summary>
    public readonly bool IsAirLocked =>
        Status == MithrilAqueductSiphonStatus.AirLocked ||
        AirLockFraction01 > MithrilAqueductSiphonEngine.PrimedAirLockThreshold01;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="MithrilAqueductSiphonEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MithrilAqueductSiphonSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int PrimingCount;
    public int SiphoningCount;
    public int AirLockedCount;
    public int CavitatingCount;
    public int SiltChokedCount;
    public int BreachFloodingCount;
    public float TotalMassFlowKgPerSec;
    public float MeanCrestPressureKpa;
    public float MinCrestPressureKpa;
    public float MeanAirLockFraction01;
    public float MeanCavitationVapor01;
    public float MeanWeirHeadMeters;
    public float TotalEntrainedSiltKg;
    public float MeanSiltChoke01;
    public float TotalTransferredWaterKg;
    public float TotalBreachVentedKg;
    public uint TotalCavitationBleeds;
    public uint TotalBreachEvents;
    public int CoupledVoxelsStepped;
    public int CoupledDfCellsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class MithrilAqueductSiphonSnapshot
{
    public MithrilAqueductSiphonSnapshotFrame Frame;
    public readonly MithrilAqueductSiphonNode[] Nodes =
        new MithrilAqueductSiphonNode[MithrilAqueductSiphonEngine.MaxNodes];
    public int NodeCount;
    public float OpenBleedValveRatio;
    public bool Initialized;

    public void CopyFrom(
        in MithrilAqueductSiphonSnapshotFrame frame,
        ReadOnlySpan<MithrilAqueductSiphonNode> sourceNodes,
        float openBleedValveRatio = 1.0f)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        NodeCount = count;
        OpenBleedValveRatio = openBleedValveRatio;
        Initialized = true;
    }
}

/// <summary>
/// Pure C# 60 Hz deterministic dwarven mithril aqueduct inverted U-bend siphon engine.
/// Models authentic inverted U-bend air-lock priming (Law XI: no hardcoded bounding boxes),
/// Bernoulli crest absolute pressure and cavitation vapor bleed, broad-crested weir discharge head,
/// velocity-dependent silt entrainment/deposition, and structural breach flood venting coupled to
/// <see cref="VoxelWorld"/>, <see cref="DfPressurizedHydrologyEngine"/>, and <see cref="CausalFluxBus"/>.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class MithrilAqueductSiphonEngine
{
    public const int MaxNodes = 16;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const byte SourcePillarId = 22;

    public const float AtmosphericPressureKpa = 101.325f;
    public const float WaterDensityKgM3 = 1000.0f;
    public const float GravityMs2 = 9.81f;
    public const float AmbientCavernTempK = 289.15f;
    public const float MinTempK = 265.0f;
    public const float MaxTempK = 420.0f;

    public const float DefaultSpanLengthMeters = 7.5f;
    public const float MinSpanLengthMeters = 3.0f;
    public const float MaxSpanLengthMeters = 18.0f;
    public const float DefaultCrestLiftMeters = 2.8f;
    public const float MinCrestLiftMeters = 0.6f;
    public const float MaxCrestLiftMeters = 10.2f;
    public const float DefaultConduitRadiusMeters = 0.24f;
    public const float MinConduitRadiusMeters = 0.10f;
    public const float MaxConduitRadiusMeters = 0.65f;
    public const float DefaultWeirOffsetMeters = -0.75f;

    public const float PrimedAirLockThreshold01 = 0.14f;
    public const float CavitationOnsetVapor01 = 0.18f;
    public const float VaporLockThreshold01 = 0.72f;
    public const float SiltChokeThreshold01 = 0.62f;
    public const float BreachIntegrityThreshold01 = 0.35f;

    public const float ScourVelocityThresholdMps = 1.45f;
    public const float DepositVelocityThresholdMps = 0.72f;

    private const float BroadCrestedWeirCoeff = 1.70f;
    private const float CavitationMarginKpa = 16.0f;
    private const float MaxEntrainedSiltKg = 120.0f;

    private readonly MithrilAqueductSiphonNode[] _nodes = new MithrilAqueductSiphonNode[MaxNodes];
    private readonly float[] _waterTransferAccumKg = new float[MaxNodes];
    private readonly float[] _siltDepositAccum = new float[MaxNodes];
    private readonly float[] _fluxEmitAccum = new float[MaxNodes];

    private readonly MithrilAqueductSiphonSnapshot[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<MithrilAqueductSiphonSnapshot> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private int _nodeCount;
    private uint _nextNodeId = 1u;
    private MithrilAqueductSiphonSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private DfPressurizedHydrologyEngine? _hydrology;
    private int _hydrologyOffsetX;
    private int _hydrologyOffsetY;
    private int _hydrologyOffsetZ;

    public MithrilAqueductSiphonEngine()
    {
        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].OpenBleedValveRatio = 1.0f;
        _snapshotBuffer = new DoubleBufferedSnapshot<MithrilAqueductSiphonSnapshot>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodeCount;
    public ref readonly MithrilAqueductSiphonSnapshotFrame LatestFrame => ref _latestFrame;
    public DoubleBufferedSnapshot<MithrilAqueductSiphonSnapshot> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<MithrilAqueductSiphonNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;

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
        Array.Clear(_nodes, 0, _nodes.Length);
        Array.Clear(_waterTransferAccumKg, 0, _waterTransferAccumKg.Length);
        Array.Clear(_siltDepositAccum, 0, _siltDepositAccum.Length);
        Array.Clear(_fluxEmitAccum, 0, _fluxEmitAccum.Length);
        _nodeCount = 0;
        _nextNodeId = 1u;
        _latestFrame = default;
        PublishSnapshotInternal();
    }

    public uint RegisterSiphon(
        Vector3 position,
        Vector3 flowDirection,
        float spanLengthMeters = DefaultSpanLengthMeters,
        float crestLiftMeters = DefaultCrestLiftMeters,
        float conduitRadiusMeters = DefaultConduitRadiusMeters,
        float weirOffsetMeters = DefaultWeirOffsetMeters,
        MithrilAqueductConduitProfile profile = MithrilAqueductConduitProfile.RunicVaultedArch,
        bool bleedValveOpen = true,
        float initialAirLockFraction01 = 0.65f)
    {
        if (_nodeCount >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        Vector3 flatDir = new(
            float.IsFinite(flowDirection.X) ? flowDirection.X : 1.0f,
            0.0f,
            float.IsFinite(flowDirection.Z) ? flowDirection.Z : 0.0f);
        Vector3 safeDir = flatDir.LengthSquared() > 1e-6f
            ? Vector3.Normalize(flatDir)
            : Vector3.UnitX;

        float safeSpan = float.IsFinite(spanLengthMeters)
            ? Math.Clamp(spanLengthMeters, MinSpanLengthMeters, MaxSpanLengthMeters)
            : DefaultSpanLengthMeters;
        float safeLift = float.IsFinite(crestLiftMeters)
            ? Math.Clamp(crestLiftMeters, MinCrestLiftMeters, MaxCrestLiftMeters)
            : DefaultCrestLiftMeters;
        float safeRadius = float.IsFinite(conduitRadiusMeters)
            ? Math.Clamp(conduitRadiusMeters, MinConduitRadiusMeters, MaxConduitRadiusMeters)
            : DefaultConduitRadiusMeters;
        float safeWeir = float.IsFinite(weirOffsetMeters)
            ? Math.Clamp(weirOffsetMeters, -6.0f, 1.5f)
            : DefaultWeirOffsetMeters;
        float safeAirLock = float.IsFinite(initialAirLockFraction01)
            ? Math.Clamp(initialAirLockFraction01, 0.0f, 1.0f)
            : 0.65f;

        uint id = _nextNodeId++;
        int slot = _nodeCount;
        _nodes[slot] = new MithrilAqueductSiphonNode
        {
            NodeId = id,
            Position = safePos,
            FlowDirection = safeDir,
            SpanLengthMeters = safeSpan,
            CrestLiftMeters = safeLift,
            ConduitRadiusMeters = safeRadius,
            WeirCrestElevationOffsetMeters = safeWeir,
            CrestAbsolutePressureKpa = AtmosphericPressureKpa,
            AirLockFraction01 = safeAirLock,
            PrimingProgress01 = 1.0f - safeAirLock,
            ConduitIntegrity01 = 1.0f,
            BrineTempK = AmbientCavernTempK,
            Profile = profile,
            Status = safeAirLock > PrimedAirLockThreshold01
                ? MithrilAqueductSiphonStatus.AirLocked
                : MithrilAqueductSiphonStatus.Priming,
            IsActive = 1,
            RunicBleedValveOpen = bleedValveOpen ? (byte)1 : (byte)0
        };

        _waterTransferAccumKg[slot] = 0.0f;
        _siltDepositAccum[slot] = 0.0f;
        _fluxEmitAccum[slot] = 0.0f;
        _nodeCount++;
        return id;
    }

    public bool TrySetBleedValve(uint nodeId, bool open)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].RunicBleedValveOpen = open ? (byte)1 : (byte)0;
        return true;
    }

    public int SetAllBleedValves(bool open)
    {
        int updated = 0;
        byte val = open ? (byte)1 : (byte)0;
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].RunicBleedValveOpen = val;
                updated++;
            }
        }
        return updated;
    }

    public bool TryPrimeSiphon(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualPrimeRequested = 1;
        _nodes[idx].RunicBleedValveOpen = 1;
        return true;
    }

    public int PrimeAllSiphons()
    {
        int queued = 0;
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualPrimeRequested = 1;
                _nodes[i].RunicBleedValveOpen = 1;
                queued++;
            }
        }
        return queued;
    }

    public bool TryFlushSilt(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualFlushSiltRequested = 1;
        return true;
    }

    public int FlushAllSilt()
    {
        int queued = 0;
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualFlushSiltRequested = 1;
                queued++;
            }
        }
        return queued;
    }

    public bool TrySetCrestLift(uint nodeId, float crestLiftMeters)
    {
        if (!float.IsFinite(crestLiftMeters))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].CrestLiftMeters = Math.Clamp(crestLiftMeters, MinCrestLiftMeters, MaxCrestLiftMeters);
        return true;
    }

    public bool TryTriggerBreach(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualBreachRequested = 1;
        return true;
    }

    public bool TryRepairSiphon(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualRepairRequested = 1;
        return true;
    }

    public int RepairAllSiphons()
    {
        int repaired = 0;
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualRepairRequested = 1;
                repaired++;
            }
        }
        return repaired;
    }

    public bool TryGetNode(uint nodeId, out MithrilAqueductSiphonNode node)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            node = default;
            return false;
        }
        node = _nodes[idx];
        return true;
    }

    private int FindNodeIndex(uint nodeId)
    {
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].NodeId == nodeId)
            {
                return i;
            }
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Analytical Fluid Mechanics Helpers
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeVaporPressureKpa(float tempK)
    {
        float safeTempK = float.IsFinite(tempK) ? Math.Clamp(tempK, MinTempK, MaxTempK) : AmbientCavernTempK;
        float tempC = SimulationConstants.KelvinToCelsius(safeTempK);
        if (tempC <= 0.0f)
        {
            return 0.611f;
        }
        // Magnus-Tetens saturation vapor pressure approximation in kPa
        float exponent = (17.27f * tempC) / (tempC + 237.3f);
        return Math.Clamp(0.61078f * MathF.Exp(exponent), 0.611f, 350.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCrestPressureKpa(
        float intakeHeadMeters,
        float crestLiftMeters,
        float flowVelocityMps,
        float siltFraction01,
        float airLockFraction01)
    {
        float safeIntake = float.IsFinite(intakeHeadMeters) ? Math.Clamp(intakeHeadMeters, 0.0f, 30.0f) : 0.0f;
        float safeLift = float.IsFinite(crestLiftMeters) ? Math.Clamp(crestLiftMeters, 0.0f, 15.0f) : DefaultCrestLiftMeters;
        float safeVel = float.IsFinite(flowVelocityMps) ? Math.Clamp(flowVelocityMps, 0.0f, 25.0f) : 0.0f;
        float safeSilt = float.IsFinite(siltFraction01) ? Math.Clamp(siltFraction01, 0.0f, 1.0f) : 0.0f;
        float safeAir = float.IsFinite(airLockFraction01) ? Math.Clamp(airLockFraction01, 0.0f, 1.0f) : 0.0f;

        float hydrostaticKpa = (WaterDensityKgM3 * GravityMs2 * (safeIntake - safeLift)) * 0.001f;
        float dynamicBernoulliKpa = 0.5f * WaterDensityKgM3 * safeVel * safeVel * 0.001f;
        float frictionLossKpa = dynamicBernoulliKpa * (0.28f + (1.35f * safeSilt));

        // When air-locked, crown approaches cavern atmospheric pressure
        float liquidColumnKpa = AtmosphericPressureKpa + hydrostaticKpa - dynamicBernoulliKpa - frictionLossKpa;
        float blended = (liquidColumnKpa * (1.0f - safeAir)) + (AtmosphericPressureKpa * safeAir);
        return Math.Clamp(blended, 0.5f, 450.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeWeirDischargeM3S(float weirCrestWidthM, float headOverWeirMeters)
    {
        if (!float.IsFinite(weirCrestWidthM) || !float.IsFinite(headOverWeirMeters))
        {
            return 0.0f;
        }
        float b = Math.Clamp(weirCrestWidthM, 0.05f, 6.0f);
        float h = Math.Clamp(headOverWeirMeters, 0.0f, 4.0f);
        if (h <= 1e-5f)
        {
            return 0.0f;
        }
        return BroadCrestedWeirCoeff * b * MathF.Pow(h, 1.5f);
    }

    // ------------------------------------------------------------------------
    // 60 Hz Simulation Step
    // ------------------------------------------------------------------------

    public MithrilAqueductSiphonSnapshotFrame Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld = null,
        DfPressurizedHydrologyEngine? hydrology = null,
        CausalFluxBus? fluxBus = null,
        int hydrologyOffsetX = 0,
        int hydrologyOffsetY = 0,
        int hydrologyOffsetZ = 0)
    {
        fluxBus ??= _fluxBus;
        hydrology ??= _hydrology;
        if (hydrology == _hydrology && hydrologyOffsetX == 0 && hydrologyOffsetY == 0 && hydrologyOffsetZ == 0)
        {
            hydrologyOffsetX = _hydrologyOffsetX;
            hydrologyOffsetY = _hydrologyOffsetY;
            hydrologyOffsetZ = _hydrologyOffsetZ;
        }

        int activeCount = 0;
        int primingCount = 0;
        int siphoningCount = 0;
        int airLockedCount = 0;
        int cavitatingCount = 0;
        int siltChokedCount = 0;
        int breachCount = 0;

        float totalMassFlow = 0.0f;
        float sumCrestPressureKpa = 0.0f;
        float minCrestPressureKpa = float.MaxValue;
        float sumAirLock = 0.0f;
        float sumCavitation = 0.0f;
        float sumWeirHead = 0.0f;
        float totalEntrainedSilt = 0.0f;
        float sumSiltChoke = 0.0f;
        float totalTransferredWater = 0.0f;
        float totalBreachVented = 0.0f;
        uint totalBleeds = 0u;
        uint totalBreaches = 0u;
        int openBleedValves = 0;
        int coupledVoxels = 0;
        int coupledDfCells = 0;

        Span<MithrilAqueductSiphonNode> nodes = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref MithrilAqueductSiphonNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }
            activeCount++;
            if (node.RunicBleedValveOpen != 0)
            {
                openBleedValves++;
            }

            // Handle manual repair / breach requests
            if (node.ManualRepairRequested != 0)
            {
                node.ManualRepairRequested = 0;
                node.ConduitIntegrity01 = 1.0f;
                node.BreachFloodRateKgPerSec = 0.0f;
            }

            if (node.ManualBreachRequested != 0)
            {
                node.ManualBreachRequested = 0;
                if (node.ConduitIntegrity01 >= BreachIntegrityThreshold01)
                {
                    node.ConduitIntegrity01 = 0.22f;
                    node.BreachEventCount++;
                }
            }

            // 1. Sample Intake Well, Crest Vault, and Weir Outfall from VoxelWorld & DfPressurizedHydrologyEngine
            SampleAqueductStations(
                in node,
                voxelWorld,
                hydrology,
                hydrologyOffsetX,
                hydrologyOffsetY,
                hydrologyOffsetZ,
                out float intakeHeadM,
                out float outletBackwaterM,
                out float sampledTempK,
                out float intakeSiltLoad01,
                out bool crestRoofOpenAir,
                out bool intakeSolidBlocked,
                out int voxelsSampled,
                out int dfCellsSampled);

            // Sample CausalFluxBus external pressure, thermal, and seismic/shockwave impulses
            float externalShock = 0.0f;
            if (fluxBus != null)
            {
                float hydroFlux = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (float.IsFinite(hydroFlux) && hydroFlux > 0.0f)
                {
                    intakeHeadM = Math.Clamp(intakeHeadM + MathF.Min(2.4f, hydroFlux * 0.18f), 0.0f, 18.0f);
                }

                float thermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    sampledTempK = Math.Clamp(sampledTempK + MathF.Min(85.0f, thermalFlux * 7.5f), MinTempK, MaxTempK);
                }

                Vector3 crestPos = ComputeCrestPosition(in node);
                float shockFlux = fluxBus.Sample(crestPos, CausalFluxKind.KineticShockwave, microTickIndex);
                float seismicFlux = fluxBus.Sample(crestPos, CausalFluxKind.SeismicStrain, microTickIndex);
                externalShock = (float.IsFinite(shockFlux) ? shockFlux : 0.0f) +
                                (float.IsFinite(seismicFlux) ? seismicFlux : 0.0f);
                if (externalShock > 3.2f)
                {
                    float prevIntegrity = node.ConduitIntegrity01;
                    float damage = Math.Clamp((externalShock - 3.2f) * 0.015f * FixedDeltaTime, 0.0f, 0.25f);
                    node.ConduitIntegrity01 = MathF.Max(0.0f, node.ConduitIntegrity01 - damage);
                    if (prevIntegrity >= BreachIntegrityThreshold01 &&
                        node.ConduitIntegrity01 < BreachIntegrityThreshold01)
                    {
                        node.BreachEventCount++;
                    }
                }
            }

            node.IntakeHeadMeters = intakeHeadM;
            node.OutletBackwaterMeters = outletBackwaterM;
            node.BrineTempK = Math.Clamp(sampledTempK, MinTempK, MaxTempK);
            node.CoupledVoxelsSampled = voxelsSampled;
            node.CoupledDfCellsSampled = dfCellsSampled;
            coupledVoxels += voxelsSampled;
            coupledDfCells += dfCellsSampled;

            // Net driving head between intake surface and weir crest / backwater
            float effectiveOutletLevel = MathF.Max(node.WeirCrestElevationOffsetMeters, outletBackwaterM - 0.5f);
            float drivingHeadM = MathF.Max(0.0f, intakeHeadM - effectiveOutletLevel);
            node.DrivingHeadMeters = drivingHeadM;

            // 2. Inverted U-bend Air-Lock Priming & Authentic Air-Trap Continuity (Law XI)
            bool hasIntakeWater = !intakeSolidBlocked && intakeHeadM >= 0.18f;
            bool manualPrime = node.ManualPrimeRequested != 0;
            bool bleedOpen = node.RunicBleedValveOpen != 0;
            bool structuralBreach = node.ConduitIntegrity01 < BreachIntegrityThreshold01;

            if (structuralBreach)
            {
                // A fractured arch sucks cavern air into the crown and loses siphon continuity
                node.AirLockFraction01 = Math.Clamp(node.AirLockFraction01 + (0.65f * FixedDeltaTime), 0.0f, 1.0f);
                node.ManualPrimeRequested = 0;
            }
            else if (!hasIntakeWater)
            {
                // Unsubmerged intake mouth ingests cavern air and breaks the inverted U-bend lock
                float drainRate = 0.28f + (bleedOpen ? 0.18f : 0.0f);
                node.AirLockFraction01 = Math.Clamp(node.AirLockFraction01 + (drainRate * FixedDeltaTime), 0.0f, 1.0f);
                node.ManualPrimeRequested = 0;
            }
            else
            {
                // Intake is submerged: priming occurs when trapped crown air vents via runic bleed valve,
                // surge pressure exceeds crest rise, or manual hand-pump priming purges the crown.
                // If the crown sits in an open cavern without a sealed stone arch vault and bleed is closed,
                // entrained air bubbles accumulate more slowly; sealed/bleed-open conduits purge smoothly.
                float selfPrimeHeadRatio = intakeHeadM / MathF.Max(0.5f, node.CrestLiftMeters);
                float profileGain = node.Profile == MithrilAqueductConduitProfile.RunicVaultedArch ? 1.15f : 0.92f;
                float sealPenalty = crestRoofOpenAir && !bleedOpen ? 0.45f : 1.0f;

                if (manualPrime || bleedOpen || selfPrimeHeadRatio >= 0.72f)
                {
                    float purgeRate = (0.22f + (0.34f * MathF.Min(selfPrimeHeadRatio, 1.8f))) * profileGain * sealPenalty;
                    if (manualPrime)
                    {
                        purgeRate += 0.95f;
                    }
                    node.AirLockFraction01 = MathF.Max(0.0f, node.AirLockFraction01 - (purgeRate * FixedDeltaTime));
                    if (node.AirLockFraction01 <= 0.02f)
                    {
                        node.ManualPrimeRequested = 0;
                    }
                }
                else
                {
                    // Closed bleed valve with low intake head leaves an air pocket trapped at the crown
                    float bubbleAccum = 0.06f * (1.0f - Math.Clamp(selfPrimeHeadRatio, 0.0f, 1.0f));
                    node.AirLockFraction01 = Math.Clamp(node.AirLockFraction01 + (bubbleAccum * FixedDeltaTime), 0.0f, 1.0f);
                }
            }
            node.PrimingProgress01 = 1.0f - node.AirLockFraction01;

            // 3. Hydraulic Velocity, Silt Resistance & Crest Bernoulli Cavitation
            float pipeAreaM2 = MathF.PI * node.ConduitRadiusMeters * node.ConduitRadiusMeters;
            float siltOcclusion = Math.Clamp(node.DepositedSiltFraction01 * 0.78f, 0.0f, 0.82f);
            float effectiveAreaM2 = pipeAreaM2 * (1.0f - siltOcclusion);

            float continuityFactor = node.AirLockFraction01 <= PrimedAirLockThreshold01
                ? 1.0f - (node.AirLockFraction01 / PrimedAirLockThreshold01) * 0.35f
                : MathF.Max(0.0f, (1.0f - node.AirLockFraction01) * 0.12f);

            float frictionCoeff = node.Profile == MithrilAqueductConduitProfile.DeepCrestSiphon ? 1.45f : 1.15f;
            frictionCoeff += node.DepositedSiltFraction01 * 2.6f;

            float rawTorricelliVel = hasIntakeWater && drivingHeadM > 0.005f
                ? MathF.Sqrt((2.0f * GravityMs2 * drivingHeadM) / (1.0f + frictionCoeff))
                : 0.0f;

            float targetVelocity = rawTorricelliVel * continuityFactor * (1.0f - (0.65f * node.CavitationVaporFraction01));
            if (node.ManualFlushSiltRequested != 0 && hasIntakeWater)
            {
                targetVelocity = MathF.Max(targetVelocity, 2.35f * (1.0f - (0.5f * node.AirLockFraction01)));
            }

            node.FlowVelocityMps += (targetVelocity - node.FlowVelocityMps) * Math.Clamp(5.0f * FixedDeltaTime, 0.0f, 1.0f);
            if (!hasIntakeWater && node.FlowVelocityMps < 0.02f)
            {
                node.FlowVelocityMps = 0.0f;
            }

            float crestPressureKpa = ComputeCrestPressureKpa(
                intakeHeadM,
                node.CrestLiftMeters,
                node.FlowVelocityMps,
                node.DepositedSiltFraction01,
                node.AirLockFraction01);
            node.CrestAbsolutePressureKpa = crestPressureKpa;

            float vaporPressureKpa = ComputeVaporPressureKpa(node.BrineTempK);
            float cavitationThresholdKpa = vaporPressureKpa + CavitationMarginKpa;
            float bleedRateKgPerSec = 0.0f;

            if (!structuralBreach && hasIntakeWater && crestPressureKpa < cavitationThresholdKpa &&
                node.AirLockFraction01 < 0.65f)
            {
                float deficit01 = Math.Clamp((cavitationThresholdKpa - crestPressureKpa) / 42.0f, 0.05f, 1.0f);
                float prevVapor = node.CavitationVaporFraction01;
                node.CavitationVaporFraction01 = Math.Clamp(
                    node.CavitationVaporFraction01 + (deficit01 * 0.42f * FixedDeltaTime),
                    0.0f,
                    1.0f);

                // Severe collapsing cavitation micro-jets pit the mithril crown unless bled
                if (node.CavitationVaporFraction01 > 0.45f && !bleedOpen)
                {
                    float prevIntegrity = node.ConduitIntegrity01;
                    node.ConduitIntegrity01 = MathF.Max(0.0f, node.ConduitIntegrity01 - (0.018f * deficit01 * FixedDeltaTime));
                    if (prevIntegrity >= BreachIntegrityThreshold01 &&
                        node.ConduitIntegrity01 < BreachIntegrityThreshold01)
                    {
                        node.BreachEventCount++;
                    }
                }

                if (bleedOpen && node.CavitationVaporFraction01 > 0.04f)
                {
                    float bleedMass = Math.Clamp(node.CavitationVaporFraction01 * 1.45f, 0.05f, 1.8f);
                    node.CavitationVaporFraction01 = MathF.Max(0.0f, node.CavitationVaporFraction01 - (0.55f * FixedDeltaTime));
                    bleedRateKgPerSec = bleedMass;
                    node.TotalCavitationBledKg += bleedRateKgPerSec * FixedDeltaTime;
                    if (prevVapor <= CavitationOnsetVapor01 && node.CavitationVaporFraction01 > 0.02f)
                    {
                        node.CavitationBleedCount++;
                    }
                }
            }
            else
            {
                float collapseRate = bleedOpen ? 0.65f : 0.25f;
                if (node.CavitationVaporFraction01 > 0.02f && bleedOpen)
                {
                    bleedRateKgPerSec = node.CavitationVaporFraction01 * 0.55f;
                    node.TotalCavitationBledKg += bleedRateKgPerSec * FixedDeltaTime;
                }
                node.CavitationVaporFraction01 = MathF.Max(0.0f, node.CavitationVaporFraction01 - (collapseRate * FixedDeltaTime));
            }
            node.CavitationBleedRateKgPerSec = bleedRateKgPerSec;

            // 4. Mass Flow & Broad-Crested Weir Discharge Head
            float volumetricFlowM3S = structuralBreach
                ? 0.0f
                : (effectiveAreaM2 * node.FlowVelocityMps * (1.0f - (0.35f * node.CavitationVaporFraction01)));
            float massFlowKgPerSec = Math.Clamp(volumetricFlowM3S * WaterDensityKgM3, 0.0f, 1800.0f);
            node.MassFlowKgPerSec = massFlowKgPerSec;
            node.TotalTransferredWaterKg += massFlowKgPerSec * FixedDeltaTime;

            float weirCrestWidthM = MathF.Max(0.45f, node.ConduitRadiusMeters * 2.8f);
            float targetWeirHeadM = volumetricFlowM3S > 1e-5f
                ? MathF.Pow(volumetricFlowM3S / (BroadCrestedWeirCoeff * weirCrestWidthM), 2.0f / 3.0f)
                : 0.0f;
            node.WeirDischargeHeadMeters += (Math.Clamp(targetWeirHeadM, 0.0f, 2.5f) - node.WeirDischargeHeadMeters) *
                                            Math.Clamp(6.0f * FixedDeltaTime, 0.0f, 1.0f);

            // 5. Silt Entrainment, Scour, and Lower-Bend Deposition
            if (massFlowKgPerSec > 0.1f)
            {
                float inflowSiltRate = (massFlowKgPerSec * 0.0045f) * (0.15f + intakeSiltLoad01);
                node.EntrainedSiltKg = Math.Clamp(node.EntrainedSiltKg + (inflowSiltRate * FixedDeltaTime), 0.0f, MaxEntrainedSiltKg);
            }

            if (node.ManualFlushSiltRequested != 0 || node.FlowVelocityMps >= ScourVelocityThresholdMps)
            {
                float scourDrive = node.ManualFlushSiltRequested != 0
                    ? 0.42f
                    : Math.Clamp((node.FlowVelocityMps - ScourVelocityThresholdMps) * 0.12f, 0.02f, 0.35f);
                float scouredFrac = MathF.Min(node.DepositedSiltFraction01, scourDrive * FixedDeltaTime);
                node.DepositedSiltFraction01 = MathF.Max(0.0f, node.DepositedSiltFraction01 - scouredFrac);
                node.EntrainedSiltKg = Math.Clamp(node.EntrainedSiltKg + (scouredFrac * 18.0f), 0.0f, MaxEntrainedSiltKg);

                // Discharge suspended silt out onto the weir apron
                float dischargedSiltKg = MathF.Min(node.EntrainedSiltKg, (0.35f + scourDrive * 3.0f) * FixedDeltaTime);
                node.EntrainedSiltKg = MathF.Max(0.0f, node.EntrainedSiltKg - dischargedSiltKg);
                _siltDepositAccum[i] += dischargedSiltKg;

                if (node.DepositedSiltFraction01 <= 0.02f)
                {
                    node.ManualFlushSiltRequested = 0;
                }
            }
            else if (node.EntrainedSiltKg > 0.05f && node.FlowVelocityMps < DepositVelocityThresholdMps)
            {
                float settleKg = MathF.Min(node.EntrainedSiltKg, (0.18f + intakeSiltLoad01 * 0.45f) * FixedDeltaTime);
                node.EntrainedSiltKg = MathF.Max(0.0f, node.EntrainedSiltKg - settleKg);
                node.DepositedSiltFraction01 = Math.Clamp(node.DepositedSiltFraction01 + (settleKg * 0.032f), 0.0f, 0.96f);
            }

            // 6. Breach Flood Venting
            float breachRateKgPerSec = 0.0f;
            if (structuralBreach && hasIntakeWater)
            {
                float breachHead = MathF.Max(0.25f, intakeHeadM);
                float breachVel = MathF.Sqrt(2.0f * GravityMs2 * breachHead);
                float breachArea = pipeAreaM2 * (1.15f - node.ConduitIntegrity01);
                breachRateKgPerSec = Math.Clamp(breachArea * breachVel * WaterDensityKgM3, 4.0f, 1400.0f);
                node.TotalBreachVentedKg += breachRateKgPerSec * FixedDeltaTime;
            }
            node.BreachFloodRateKgPerSec = breachRateKgPerSec;

            // 7. Couple Water Transfer, Silt Deposition & Breach Floods to VoxelWorld, Hydrology & CausalFluxBus
            _waterTransferAccumKg[i] += (massFlowKgPerSec + breachRateKgPerSec) * FixedDeltaTime;
            if (voxelWorld != null && (microTickIndex % 4UL) == 0UL)
            {
                CoupleAqueductToVoxelWorld(
                    in node,
                    voxelWorld,
                    ref _waterTransferAccumKg[i],
                    ref _siltDepositAccum[i],
                    structuralBreach);
            }

            if (hydrology != null)
            {
                CoupleAqueductToHydrology(
                    in node,
                    hydrology,
                    hydrologyOffsetX,
                    hydrologyOffsetY,
                    hydrologyOffsetZ,
                    structuralBreach);
            }

            if (fluxBus != null)
            {
                EmitAqueductCausalFlux(in node, fluxBus, microTickIndex, ref _fluxEmitAccum[i], structuralBreach);
            }

            // 8. Operational Status Classification
            if (structuralBreach)
            {
                node.Status = MithrilAqueductSiphonStatus.BreachFlooding;
                breachCount++;
            }
            else if (!hasIntakeWater && node.AirLockFraction01 > 0.75f && node.FlowVelocityMps < 0.05f)
            {
                node.Status = MithrilAqueductSiphonStatus.Dry;
            }
            else if (node.DepositedSiltFraction01 >= SiltChokeThreshold01 && node.FlowVelocityMps < 0.45f)
            {
                node.Status = MithrilAqueductSiphonStatus.SiltChoked;
                siltChokedCount++;
            }
            else if (node.CavitationVaporFraction01 >= CavitationOnsetVapor01)
            {
                node.Status = MithrilAqueductSiphonStatus.Cavitating;
                cavitatingCount++;
            }
            else if (node.AirLockFraction01 <= PrimedAirLockThreshold01 && node.MassFlowKgPerSec > 0.25f)
            {
                node.Status = MithrilAqueductSiphonStatus.Siphoning;
                siphoningCount++;
            }
            else if (hasIntakeWater && (bleedOpen || node.ManualPrimeRequested != 0))
            {
                node.Status = MithrilAqueductSiphonStatus.Priming;
                primingCount++;
            }
            else
            {
                node.Status = MithrilAqueductSiphonStatus.AirLocked;
                airLockedCount++;
            }

            totalMassFlow += node.MassFlowKgPerSec;
            sumCrestPressureKpa += node.CrestAbsolutePressureKpa;
            if (node.CrestAbsolutePressureKpa < minCrestPressureKpa)
            {
                minCrestPressureKpa = node.CrestAbsolutePressureKpa;
            }
            sumAirLock += node.AirLockFraction01;
            sumCavitation += node.CavitationVaporFraction01;
            sumWeirHead += node.WeirDischargeHeadMeters;
            totalEntrainedSilt += node.EntrainedSiltKg;
            sumSiltChoke += node.DepositedSiltFraction01;
            totalTransferredWater += node.TotalTransferredWaterKg;
            totalBreachVented += node.TotalBreachVentedKg;
            totalBleeds += node.CavitationBleedCount;
            totalBreaches += node.BreachEventCount;
        }

        float openRatio = activeCount > 0 ? openBleedValves / (float)activeCount : 1.0f;
        _latestFrame = new MithrilAqueductSiphonSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            PrimingCount = primingCount,
            SiphoningCount = siphoningCount,
            AirLockedCount = airLockedCount,
            CavitatingCount = cavitatingCount,
            SiltChokedCount = siltChokedCount,
            BreachFloodingCount = breachCount,
            TotalMassFlowKgPerSec = totalMassFlow,
            MeanCrestPressureKpa = activeCount > 0 ? sumCrestPressureKpa / activeCount : AtmosphericPressureKpa,
            MinCrestPressureKpa = activeCount > 0 ? minCrestPressureKpa : AtmosphericPressureKpa,
            MeanAirLockFraction01 = activeCount > 0 ? sumAirLock / activeCount : 0.0f,
            MeanCavitationVapor01 = activeCount > 0 ? sumCavitation / activeCount : 0.0f,
            MeanWeirHeadMeters = activeCount > 0 ? sumWeirHead / activeCount : 0.0f,
            TotalEntrainedSiltKg = totalEntrainedSilt,
            MeanSiltChoke01 = activeCount > 0 ? sumSiltChoke / activeCount : 0.0f,
            TotalTransferredWaterKg = totalTransferredWater,
            TotalBreachVentedKg = totalBreachVented,
            TotalCavitationBleeds = totalBleeds,
            TotalBreachEvents = totalBreaches,
            CoupledVoxelsStepped = coupledVoxels,
            CoupledDfCellsStepped = coupledDfCells
        };

        PublishSnapshotInternal(openRatio);
        return _latestFrame;
    }

    public void CaptureSnapshot(MithrilAqueductSiphonSnapshot targetBuffer)
    {
        float openRatio = ComputeOpenBleedRatio();
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount), openRatio);
    }

    private float ComputeOpenBleedRatio()
    {
        int active = 0;
        int open = 0;
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                active++;
                if (_nodes[i].RunicBleedValveOpen != 0)
                {
                    open++;
                }
            }
        }
        return active > 0 ? open / (float)active : 1.0f;
    }

    private void PublishSnapshotInternal(float openRatio = 1.0f)
    {
        _snapshotBufferIdx ^= 1;
        MithrilAqueductSiphonSnapshot next = _snapshotBuffers[_snapshotBufferIdx];
        next.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount), openRatio);
        _snapshotBuffer.Publish(next);
    }

    // ------------------------------------------------------------------------
    // Spatial Coupling (VoxelWorld, DfPressurizedHydrologyEngine, CausalFluxBus)
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeCrestPosition(in MithrilAqueductSiphonNode node) =>
        node.Position + (node.FlowDirection * (node.SpanLengthMeters * 0.5f)) + new Vector3(0.0f, node.CrestLiftMeters, 0.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeWeirPosition(in MithrilAqueductSiphonNode node) =>
        node.Position + (node.FlowDirection * node.SpanLengthMeters) + new Vector3(0.0f, node.WeirCrestElevationOffsetMeters, 0.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsWaterMaterial(MaterialId mat)
    {
        return mat == MaterialId.LiquidWater;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsSiltMaterial(MaterialId mat)
    {
        return mat == MaterialId.SoilSilt || mat == MaterialId.RockMudstone;
    }

    private static void SampleAqueductStations(
        in MithrilAqueductSiphonNode node,
        VoxelWorld? voxelWorld,
        DfPressurizedHydrologyEngine? hydrology,
        int offsetX,
        int offsetY,
        int offsetZ,
        out float intakeHeadM,
        out float outletBackwaterM,
        out float tempK,
        out float intakeSiltLoad01,
        out bool crestRoofOpenAir,
        out bool intakeSolidBlocked,
        out int voxelsSampled,
        out int dfCellsSampled)
    {
        intakeHeadM = 0.0f;
        outletBackwaterM = 0.0f;
        tempK = AmbientCavernTempK;
        intakeSiltLoad01 = 0.10f;
        crestRoofOpenAir = true;
        intakeSolidBlocked = false;
        voxelsSampled = 0;
        dfCellsSampled = 0;

        Vector3 crestPos = ComputeCrestPosition(in node);
        Vector3 weirPos = ComputeWeirPosition(in node);

        int ix = (int)MathF.Floor(node.Position.X);
        int iy = (int)MathF.Floor(node.Position.Y);
        int iz = (int)MathF.Floor(node.Position.Z);

        int wx = (int)MathF.Floor(weirPos.X);
        int wy = (int)MathF.Floor(weirPos.Y);
        int wz = (int)MathF.Floor(weirPos.Z);

        if (voxelWorld != null)
        {
            float intakeWaterCols = 0.0f;
            float tempSum = 0.0f;
            int tempCount = 0;
            float siltSum = 0.0f;

            Voxel centerIntake = voxelWorld.GetVoxel(ix, iy, iz);
            if (centerIntake.IsSolid && !IsSiltMaterial(centerIntake.Material))
            {
                intakeSolidBlocked = true;
            }

            // Sample a 3x4x3 intake reservoir column around the intake mouth
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    float colDepth = 0.0f;
                    for (int dy = 0; dy <= 3; dy++)
                    {
                        Voxel v = voxelWorld.GetVoxel(ix + dx, iy + dy, iz + dz);
                        voxelsSampled++;
                        if (v.TemperatureK > 0)
                        {
                            tempSum += v.TemperatureK;
                            tempCount++;
                        }
                        if (IsWaterMaterial(v.Material) && v.FluidVolume > 0)
                        {
                            colDepth += Math.Clamp(v.FluidSlider, 0.05f, 1.0f);
                        }
                        byte siltVal = (byte)voxelWorld.GetVoxelMudSilt(ix + dx, iy + dy, iz + dz);
                        if (siltVal > 0)
                        {
                            siltSum += siltVal / 3.0f;
                        }
                        else if (IsSiltMaterial(v.Material))
                        {
                            siltSum += 0.35f;
                        }
                    }
                    if (colDepth > intakeWaterCols)
                    {
                        intakeWaterCols = colDepth;
                    }
                }
            }

            intakeHeadM = intakeWaterCols;
            if (tempCount > 0)
            {
                tempK = Math.Clamp(tempSum / tempCount, MinTempK, MaxTempK);
            }
            intakeSiltLoad01 = Math.Clamp(0.08f + (siltSum / 9.0f), 0.0f, 1.0f);

            // Sample weir outfall water depth
            float weirCol = 0.0f;
            for (int dy = 0; dy <= 2; dy++)
            {
                Voxel vw = voxelWorld.GetVoxel(wx, wy + dy, wz);
                voxelsSampled++;
                if (IsWaterMaterial(vw.Material) && vw.FluidVolume > 0)
                {
                    weirCol += Math.Clamp(vw.FluidSlider, 0.05f, 1.0f);
                }
            }
            outletBackwaterM = weirCol;

            // Sample crest arch vault: solid masonry above crown reduces atmospheric air-infiltration
            int cx = (int)MathF.Floor(crestPos.X);
            int cy = (int)MathF.Floor(crestPos.Y);
            int cz = (int)MathF.Floor(crestPos.Z);
            Voxel crestAbove = voxelWorld.GetVoxel(cx, cy + 1, cz);
            voxelsSampled++;
            crestRoofOpenAir = !crestAbove.IsSolid;
        }

        if (hydrology != null)
        {
            float kPaToMeters = 1000.0f / (MathF.Max(1.0f, hydrology.FluidDensityKgM3) * MathF.Max(0.1f, hydrology.GravityMs2));
            int hix = ix - offsetX;
            int hiy = iy - offsetY;
            int hiz = iz - offsetZ;

            for (int dy = 0; dy <= 2; dy++)
            {
                if (hydrology.TryGetCellSample(hix, hiy + dy, hiz, out DfPressurizedFluidCell hCell))
                {
                    dfCellsSampled++;
                    if (!hCell.IsSolid && hCell.HasFluid)
                    {
                        float cellDepthM = hCell.WaterDepth / 7.0f;
                        float headM = MathF.Max(cellDepthM, hCell.PressureHeadKPa * kPaToMeters);
                        intakeHeadM = MathF.Max(intakeHeadM, headM + dy);
                        intakeSiltLoad01 = Math.Clamp(
                            intakeSiltLoad01 + ((hCell.MudSilt + hCell.SuspendedSilt) * 0.14f),
                            0.0f,
                            1.0f);
                    }
                }
            }

            int hwx = wx - offsetX;
            int hwy = wy - offsetY;
            int hwz = wz - offsetZ;
            if (hydrology.TryGetCellSample(hwx, hwy, hwz, out DfPressurizedFluidCell wCell))
            {
                dfCellsSampled++;
                if (!wCell.IsSolid && wCell.HasFluid)
                {
                    outletBackwaterM = MathF.Max(outletBackwaterM, wCell.WaterDepth / 7.0f);
                }
            }
        }
    }

    private static void CoupleAqueductToVoxelWorld(
        in MithrilAqueductSiphonNode node,
        VoxelWorld voxelWorld,
        ref float transferAccumKg,
        ref float siltAccumKg,
        bool structuralBreach)
    {
        if (transferAccumKg < 35.0f && siltAccumKg < 0.8f)
        {
            return;
        }

        Vector3 targetPos = structuralBreach ? ComputeCrestPosition(in node) : ComputeWeirPosition(in node);
        int tx = (int)MathF.Floor(targetPos.X);
        int ty = (int)MathF.Floor(targetPos.Y);
        int tz = (int)MathF.Floor(targetPos.Z);

        if (transferAccumKg >= 35.0f)
        {
            int ix = (int)MathF.Floor(node.Position.X);
            int iy = (int)MathF.Floor(node.Position.Y);
            int iz = (int)MathF.Floor(node.Position.Z);

            Voxel intakeVox = voxelWorld.GetVoxel(ix, iy, iz);
            byte transferByte = (byte)Math.Clamp((int)(transferAccumKg * 0.12f), 8, 64);

            // Draw down intake voxel if partially bounded reservoir (leave deep aquifers flowing)
            if (IsWaterMaterial(intakeVox.Material) && intakeVox.FluidVolume > 32)
            {
                byte nextVol = (byte)Math.Max(16, intakeVox.FluidVolume - (transferByte / 2));
                voxelWorld.SetVoxel(ix, iy, iz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    intakeVox.TemperatureK,
                    intakeVox.Bioluminescence,
                    fluidVolume: nextVol));
            }

            // Deposit water at weir outfall or breach drop point
            int depositY = structuralBreach ? (int)MathF.Floor(node.Position.Y) : ty;
            Voxel outVox = voxelWorld.GetVoxel(tx, depositY, tz);
            ushort fluidTempK = (ushort)Math.Clamp((int)MathF.Round(node.BrineTempK), 273, 400);
            if (outVox.IsAir)
            {
                voxelWorld.SetVoxel(tx, depositY, tz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    fluidTempK,
                    0,
                    fluidVolume: transferByte));
                transferAccumKg = MathF.Max(0.0f, transferAccumKg - 35.0f);
            }
            else if (IsWaterMaterial(outVox.Material) && outVox.FluidVolume < 245)
            {
                byte nextOutVol = (byte)Math.Min(255, outVox.FluidVolume + transferByte);
                voxelWorld.SetVoxel(tx, depositY, tz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    fluidTempK,
                    outVox.Bioluminescence,
                    fluidVolume: nextOutVol));
                transferAccumKg = MathF.Max(0.0f, transferAccumKg - 35.0f);
            }
            else
            {
                transferAccumKg = MathF.Min(transferAccumKg, 120.0f);
            }
        }

        if (siltAccumKg >= 0.8f)
        {
            Voxel floorVox = voxelWorld.GetVoxel(tx, ty - 1, tz);
            if (floorVox.IsSolid)
            {
                byte currentSilt = (byte)voxelWorld.GetVoxelMudSilt(tx, ty - 1, tz);
                if (currentSilt < 3)
                {
                    voxelWorld.SetVoxelMudSilt(tx, ty - 1, tz, (byte)(currentSilt + 1));
                }
            }
            siltAccumKg = MathF.Max(0.0f, siltAccumKg - 0.8f);
        }
    }

    private static void CoupleAqueductToHydrology(
        in MithrilAqueductSiphonNode node,
        DfPressurizedHydrologyEngine hydrology,
        int offsetX,
        int offsetY,
        int offsetZ,
        bool structuralBreach)
    {
        Vector3 outfallPos = structuralBreach
            ? new Vector3(
                node.Position.X + (node.FlowDirection.X * node.SpanLengthMeters * 0.5f),
                node.Position.Y,
                node.Position.Z + (node.FlowDirection.Z * node.SpanLengthMeters * 0.5f))
            : ComputeWeirPosition(in node);

        int hx = (int)MathF.Floor(outfallPos.X) - offsetX;
        int hy = (int)MathF.Floor(outfallPos.Y) - offsetY;
        int hz = (int)MathF.Floor(outfallPos.Z) - offsetZ;
        if (!hydrology.InBounds(hx, hy, hz))
        {
            return;
        }

        ref DfPressurizedFluidCell outCell = ref hydrology.GetCell(hx, hy, hz);
        if (outCell.IsSolid)
        {
            return;
        }

        float activeRate = structuralBreach ? node.BreachFloodRateKgPerSec : node.MassFlowKgPerSec;
        if (activeRate <= 0.1f)
        {
            return;
        }

        byte addDepth = activeRate > 120.0f ? (byte)2 : (byte)1;
        hydrology.AddWater(hx, hy, hz, addDepth);

        float jetSpeed = Math.Clamp(node.FlowVelocityMps + (structuralBreach ? 2.5f : 0.0f), 0.2f, 14.0f);
        outCell.FlowVelocityX = node.FlowDirection.X * jetSpeed;
        outCell.FlowVelocityZ = node.FlowDirection.Z * jetSpeed;
        outCell.FlowVelocityY = structuralBreach ? -2.4f : -0.6f;

        float kPaGain = Math.Clamp(node.DrivingHeadMeters * 9.81f, 0.5f, 120.0f);
        outCell.PressureHeadKPa = Math.Clamp(MathF.Max(outCell.PressureHeadKPa, kPaGain), 0.0f, 1500.0f);

        if (node.EntrainedSiltKg > 2.5f && outCell.SuspendedSilt < 3)
        {
            outCell.SuspendedSilt = (byte)Math.Min(3, outCell.SuspendedSilt + 1);
        }
    }

    private static void EmitAqueductCausalFlux(
        in MithrilAqueductSiphonNode node,
        CausalFluxBus fluxBus,
        ulong microTickIndex,
        ref float fluxAccum,
        bool structuralBreach)
    {
        if (structuralBreach && node.BreachFloodRateKgPerSec > 1.0f)
        {
            fluxAccum += (2.5f + (node.BreachFloodRateKgPerSec * 0.02f)) * FixedDeltaTime;
            if (fluxAccum >= 0.25f)
            {
                fluxAccum -= 0.25f;
                Vector3 crestPos = ComputeCrestPosition(in node);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    crestPos,
                    Math.Clamp(node.BreachFloodRateKgPerSec * 0.04f, 1.5f, 11.0f),
                    8.5f,
                    microTickIndex,
                    CausalFluxKind.HydrologyPressure,
                    SourcePillarId));
                fluxBus.Emit(CausalFluxQuantum.Create(
                    crestPos,
                    4.2f,
                    6.0f,
                    microTickIndex,
                    CausalFluxKind.KineticShockwave,
                    SourcePillarId));
            }
            return;
        }

        if (node.CavitationVaporFraction01 >= CavitationOnsetVapor01 && (microTickIndex % 10UL) == 0UL)
        {
            Vector3 crestPos = ComputeCrestPosition(in node);
            fluxBus.Emit(CausalFluxQuantum.Create(
                crestPos,
                Math.Clamp(node.CavitationVaporFraction01 * 5.2f, 0.4f, 5.5f),
                5.0f,
                microTickIndex,
                CausalFluxKind.KineticShockwave,
                SourcePillarId));
        }

        if (node.MassFlowKgPerSec >= 10.0f && (microTickIndex % 12UL) == 0UL)
        {
            Vector3 weirPos = ComputeWeirPosition(in node);
            fluxBus.Emit(CausalFluxQuantum.Create(
                weirPos,
                Math.Clamp(node.MassFlowKgPerSec * 0.025f, 0.4f, 7.5f),
                6.5f,
                microTickIndex,
                CausalFluxKind.HydrologyPressure,
                SourcePillarId));
        }
    }
}
