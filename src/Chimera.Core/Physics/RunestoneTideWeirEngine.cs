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
/// Operational hydraulic and structural regime of a <see cref="RunestoneTideWeirNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum RunestoneWeirStatus : byte
{
    DryPool = 0,
    Ponding = 1,
    SpillwayCresting = 2,
    FloodGateDischarging = 3,
    SluiceHammerSurging = 4,
    SiltChoked = 5,
    StructuralStrained = 6
}

/// <summary>
/// Dwarven hydraulic weir and spillway architectural variants.
/// </summary>
public enum RunestoneWeirKind : byte
{
    NotchedBasaltCrest = 0,
    AbyssalFloodGate = 1,
    SluiceHammerSpillway = 2
}

/// <summary>
/// Unmanaged state of a Runestone Tide Weir, Abyssal Flood-Gate, and Sluice-Hammer Spillway.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="RunestoneTideWeirEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RunestoneTideWeirNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 FlowDirection;
    public float CrestWidthMeters;
    public float NotchWidthMeters;
    public float CrestElevationMeters;
    public float UpstreamHeadMeters;
    public float OvertoppingHeadMeters;
    public float DownstreamTailwaterMeters;
    public float HydrostaticLoadKPa;
    public float BasaltShearCapacityKPa;
    public float FloodGateAperture01;
    public float TargetGateAperture01;
    public float CounterweightAngleRad;
    public float TorricelliDischargeM3PerSec;
    public float SpillwayVelocityMps;
    public float SluiceHammerCharge01;
    public float SluiceHammerImpulseKPa;
    public float SluiceHammerFatigueSlider01;
    public float SiltCrestAccumulation01;
    public float SiltScourRateKgPerSec;
    public float CisternReserveM3;
    public float CisternCapacityM3;
    public float TotalDischargedM3;
    public float TotalSiltScouredKg;
    public uint SluiceHammerStrikeCount;
    public int CoupledVoxelsSampled;
    public int CoupledDfCellsSampled;
    public RunestoneWeirStatus Status;
    public RunestoneWeirKind Kind;
    public byte IsActive;
    public byte ManualSluiceHammerRequested;
    public byte ManualClearSiltRequested;
    public byte AutoSluiceHammerEnabled;
    private byte _reserved0;
    private byte _reserved1;

    /// <summary>Normalized fill ratio [0..1] of the subterranean retention cistern behind the weir.</summary>
    public readonly float CisternFill01 =>
        CisternCapacityM3 > 0.0f
            ? Math.Clamp(CisternReserveM3 / CisternCapacityM3, 0.0f, 1.0f)
            : 0.0f;

    /// <summary>Ratio of hydrostatic + surge pressure load against basalt crest shear yield capacity.</summary>
    public readonly float StructuralLoadRatio01 =>
        BasaltShearCapacityKPa > 0.0f
            ? Math.Clamp(HydrostaticLoadKPa / BasaltShearCapacityKPa, 0.0f, 2.0f)
            : 0.0f;

    /// <summary>True when silt deposition behind the notched crest restricts spillway flow.</summary>
    public readonly bool IsSiltChoked =>
        Status == RunestoneWeirStatus.SiltChoked ||
        SiltCrestAccumulation01 >= RunestoneTideWeirEngine.SiltChokeThreshold01;

    /// <summary>True when upstream water head exceeds the notched basalt weir crest elevation.</summary>
    public readonly bool IsOvertopping => OvertoppingHeadMeters > 0.01f;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="RunestoneTideWeirEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RunestoneTideWeirSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveWeirCount;
    public int PondingCount;
    public int CrestingCount;
    public int GateDischargingCount;
    public int SurgingCount;
    public int SiltChokedCount;
    public int StrainedCount;
    public float TotalDischargeM3PerSec;
    public float MeanUpstreamHeadMeters;
    public float MeanGateAperture01;
    public float MeanSiltCrest01;
    public float MaxHydrostaticLoadKPa;
    public float TotalSiltScourKgPerSec;
    public float TotalCisternReserveM3;
    public float TotalCisternCapacityM3;
    public float TotalDischargedM3;
    public float TotalSiltScouredKg;
    public uint TotalSluiceHammerStrikes;
    public int CoupledVoxelsStepped;
    public int CoupledDfCellsStepped;
}

/// <summary>
/// Preallocated reference-type snapshot packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class RunestoneTideWeirSnapshot
{
    public RunestoneTideWeirSnapshotFrame Frame;
    public readonly RunestoneTideWeirNode[] Nodes =
        new RunestoneTideWeirNode[RunestoneTideWeirEngine.MaxWeirs];
    public int WeirCount;
    public float MeanGateAperture01;
    public bool Initialized;

    public void CopyFrom(
        in RunestoneTideWeirSnapshotFrame frame,
        ReadOnlySpan<RunestoneTideWeirNode> sourceNodes,
        float meanGateAperture01 = 0.0f)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        WeirCount = count;
        MeanGateAperture01 = meanGateAperture01;
        Initialized = true;
    }
}

/// <summary>
/// Pure C# 60 Hz deterministic Runestone Tide Weir, Abyssal Flood-Gate, and Sluice-Hammer Spillway engine.
/// Models notched basalt weir crests, Torricelli spillway crest discharge, counterweighted flood-gate leaves,
/// waterwheel-driven sluice-hammer surge impulses, and downstream silt-bed scouring coupled to
/// <see cref="VoxelWorld"/>, <see cref="DfPressurizedHydrologyEngine"/>, and <see cref="CausalFluxBus"/>.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class RunestoneTideWeirEngine
{
    public const int MaxWeirs = 16;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const byte SourcePillarId = 28;

    public const float GravityMs2 = 9.81f;
    public const float WaterDensityKgM3 = 1000.0f;
    public const float TorricelliCrestCoeff = 0.61f;
    public const float FloodGateUnderflowCoeff = 0.64f;

    public const float DefaultCrestWidthMeters = 4.20f;
    public const float MinCrestWidthMeters = 1.60f;
    public const float MaxCrestWidthMeters = 16.00f;
    public const float DefaultCrestElevationMeters = 1.80f;
    public const float MinCrestElevationMeters = 0.50f;
    public const float MaxCrestElevationMeters = 8.00f;
    public const float DefaultCisternCapacityM3 = 64.0f;
    public const float MinCisternCapacityM3 = 8.0f;
    public const float MaxCisternCapacityM3 = 1200.0f;

    public const float SiltChokeThreshold01 = 0.72f;
    public const float StrainAlertThreshold01 = 0.78f;
    public const float SluiceHammerPeakImpulseKPa = 62.0f;

    private readonly RunestoneTideWeirNode[] _nodes = new RunestoneTideWeirNode[MaxWeirs];
    private readonly float[] _outflowAccumM3 = new float[MaxWeirs];
    private readonly float[] _siltScourAccumKg = new float[MaxWeirs];
    private readonly float[] _fluxEmitAccum = new float[MaxWeirs];

    private readonly RunestoneTideWeirSnapshot[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<RunestoneTideWeirSnapshot> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private int _weirCount;
    private uint _nextNodeId = 1u;
    private RunestoneTideWeirSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private DfPressurizedHydrologyEngine? _hydrology;
    private int _hydrologyOffsetX;
    private int _hydrologyOffsetY;
    private int _hydrologyOffsetZ;

    public RunestoneTideWeirEngine()
    {
        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffer = new DoubleBufferedSnapshot<RunestoneTideWeirSnapshot>(_snapshotBuffers[0]);
    }

    public int WeirCount => _weirCount;
    public ref readonly RunestoneTideWeirSnapshotFrame LatestFrame => ref _latestFrame;
    public DoubleBufferedSnapshot<RunestoneTideWeirSnapshot> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<RunestoneTideWeirNode> Nodes => _nodes.AsSpan(0, _weirCount);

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
        Array.Clear(_outflowAccumM3, 0, _outflowAccumM3.Length);
        Array.Clear(_siltScourAccumKg, 0, _siltScourAccumKg.Length);
        Array.Clear(_fluxEmitAccum, 0, _fluxEmitAccum.Length);
        _weirCount = 0;
        _nextNodeId = 1u;
        _latestFrame = default;
        PublishSnapshotInternal(0.0f);
    }

    public uint RegisterWeir(
        Vector3 position,
        Vector3 flowDirection,
        RunestoneWeirKind kind = RunestoneWeirKind.NotchedBasaltCrest,
        float crestWidthMeters = DefaultCrestWidthMeters,
        float notchWidthMeters = 1.65f,
        float crestElevationMeters = DefaultCrestElevationMeters,
        float initialGateAperture01 = 0.25f,
        float cisternCapacityM3 = DefaultCisternCapacityM3,
        float initialUpstreamHeadMeters = 2.05f,
        bool autoSluiceHammer = true)
    {
        if (_weirCount >= MaxWeirs)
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

        float safeCrestW = float.IsFinite(crestWidthMeters)
            ? Math.Clamp(crestWidthMeters, MinCrestWidthMeters, MaxCrestWidthMeters)
            : DefaultCrestWidthMeters;
        float safeNotchW = float.IsFinite(notchWidthMeters)
            ? Math.Clamp(notchWidthMeters, 0.45f, safeCrestW * 0.85f)
            : Math.Clamp(safeCrestW * 0.40f, 0.45f, safeCrestW * 0.85f);
        float safeCrestElev = float.IsFinite(crestElevationMeters)
            ? Math.Clamp(crestElevationMeters, MinCrestElevationMeters, MaxCrestElevationMeters)
            : DefaultCrestElevationMeters;
        float safeAp = float.IsFinite(initialGateAperture01)
            ? Math.Clamp(initialGateAperture01, 0.0f, 1.0f)
            : 0.25f;
        float safeCap = float.IsFinite(cisternCapacityM3)
            ? Math.Clamp(cisternCapacityM3, MinCisternCapacityM3, MaxCisternCapacityM3)
            : DefaultCisternCapacityM3;
        float safeHead = float.IsFinite(initialUpstreamHeadMeters)
            ? Math.Clamp(initialUpstreamHeadMeters, 0.0f, 12.0f)
            : 2.05f;

        RawMaterialProperties basaltProps = MaterialRegistry.GetProperties(MaterialId.RockBasalt);
        float shearYieldKPa = MathF.Max(120.0f, basaltProps.ShearYield * 0.01f);

        uint id = _nextNodeId++;
        int slot = _weirCount;
        float initialCistern = Math.Clamp(safeCap * 0.42f, 0.0f, safeCap);

        _nodes[slot] = new RunestoneTideWeirNode
        {
            NodeId = id,
            Position = safePos,
            FlowDirection = safeDir,
            CrestWidthMeters = safeCrestW,
            NotchWidthMeters = safeNotchW,
            CrestElevationMeters = safeCrestElev,
            UpstreamHeadMeters = safeHead,
            OvertoppingHeadMeters = MathF.Max(0.0f, safeHead - safeCrestElev),
            DownstreamTailwaterMeters = 0.22f,
            HydrostaticLoadKPa = ComputeCrestHydrostaticLoadKPa(safeHead, 0.0f),
            BasaltShearCapacityKPa = shearYieldKPa,
            FloodGateAperture01 = safeAp,
            TargetGateAperture01 = safeAp,
            CounterweightAngleRad = (safeAp - 0.5f) * 0.85f,
            SluiceHammerCharge01 = kind == RunestoneWeirKind.SluiceHammerSpillway ? 0.35f : 0.15f,
            SiltCrestAccumulation01 = 0.12f,
            CisternReserveM3 = initialCistern,
            CisternCapacityM3 = safeCap,
            Status = RunestoneWeirStatus.Ponding,
            Kind = kind,
            IsActive = 1,
            AutoSluiceHammerEnabled = autoSluiceHammer ? (byte)1 : (byte)0
        };

        _outflowAccumM3[slot] = 0.0f;
        _siltScourAccumKg[slot] = 0.0f;
        _fluxEmitAccum[slot] = 0.0f;
        _weirCount++;
        return id;
    }

    public bool SetFloodGateAperture(uint nodeId, float aperture01)
    {
        if (!float.IsFinite(aperture01))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].TargetGateAperture01 = Math.Clamp(aperture01, 0.0f, 1.0f);
        return true;
    }

    public int SetAllFloodGateApertures(float aperture01)
    {
        if (!float.IsFinite(aperture01))
        {
            return 0;
        }
        float clamped = Math.Clamp(aperture01, 0.0f, 1.0f);
        int updated = 0;
        for (int i = 0; i < _weirCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].TargetGateAperture01 = clamped;
                updated++;
            }
        }
        return updated;
    }

    public bool TriggerSluiceHammer(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualSluiceHammerRequested = 1;
        return true;
    }

    public int TriggerAllSluiceHammers()
    {
        int count = 0;
        for (int i = 0; i < _weirCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualSluiceHammerRequested = 1;
                count++;
            }
        }
        return count;
    }

    public bool SetAutoSluiceHammer(uint nodeId, bool enabled)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].AutoSluiceHammerEnabled = enabled ? (byte)1 : (byte)0;
        return true;
    }

    public int SetAllAutoSluiceHammers(bool enabled)
    {
        byte flag = enabled ? (byte)1 : (byte)0;
        int count = 0;
        for (int i = 0; i < _weirCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].AutoSluiceHammerEnabled = flag;
                count++;
            }
        }
        return count;
    }

    public bool ClearSiltCrest(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualClearSiltRequested = 1;
        return true;
    }

    public int ClearAllSiltCrests()
    {
        int count = 0;
        for (int i = 0; i < _weirCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualClearSiltRequested = 1;
                count++;
            }
        }
        return count;
    }

    public float AddUpstreamInflow(uint nodeId, float volumeM3)
    {
        if (!float.IsFinite(volumeM3) || volumeM3 <= 0.0f)
        {
            return 0.0f;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return 0.0f;
        }
        ref RunestoneTideWeirNode node = ref _nodes[idx];
        float added = MathF.Min(volumeM3, MathF.Max(0.0f, node.CisternCapacityM3 - node.CisternReserveM3));
        node.CisternReserveM3 += added;
        float poolArea = MathF.Max(4.0f, node.CrestWidthMeters * 2.5f);
        node.UpstreamHeadMeters = Math.Clamp(node.UpstreamHeadMeters + (volumeM3 / poolArea), 0.0f, 12.0f);
        return added;
    }

    public bool TryGetNode(uint nodeId, out RunestoneTideWeirNode node)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx >= 0)
        {
            node = _nodes[idx];
            return true;
        }
        node = default;
        return false;
    }

    private int FindNodeIndex(uint nodeId)
    {
        for (int i = 0; i < _weirCount; i++)
        {
            if (_nodes[i].NodeId == nodeId)
            {
                return i;
            }
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Pure Torricelli & Hydraulic Weir Equations
    // ------------------------------------------------------------------------

    /// <summary>
    /// Computes Torricelli rectangular/notched basalt weir crest discharge Q = (2/3) * Cd * L_eff * sqrt(2g) * H^(3/2).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeTorricelliCrestDischargeM3PerSec(
        float notchWidthM,
        float crestWidthM,
        float overtoppingHeadM,
        float siltChoke01)
    {
        if (!float.IsFinite(overtoppingHeadM) || overtoppingHeadM <= 0.002f)
        {
            return 0.0f;
        }

        float safeNotch = Math.Clamp(notchWidthM, 0.3f, MathF.Max(0.3f, crestWidthM));
        float siltFactor = 1.0f - (0.72f * Math.Clamp(siltChoke01, 0.0f, 1.0f));
        float h = Math.Clamp(overtoppingHeadM, 0.0f, 10.0f);
        float sqrt2g = MathF.Sqrt(2.0f * GravityMs2);

        // Primary notched spillway flow + full crest overflow at deeper heads
        float notchQ = (2.0f / 3.0f) * TorricelliCrestCoeff * safeNotch * sqrt2g * MathF.Pow(h, 1.5f);
        float shoulderWidth = MathF.Max(0.0f, crestWidthM - safeNotch);
        float shoulderHead = MathF.Max(0.0f, h - 0.35f);
        float shoulderQ = shoulderHead > 0.0f
            ? (2.0f / 3.0f) * (TorricelliCrestCoeff * 0.85f) * shoulderWidth * sqrt2g * MathF.Pow(shoulderHead, 1.5f)
            : 0.0f;

        return Math.Clamp((notchQ + shoulderQ) * siltFactor, 0.0f, 160.0f);
    }

    /// <summary>
    /// Computes Torricelli underflow discharge through the counterweighted abyssal flood-gate aperture.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeFloodGateUnderflowM3PerSec(
        float gateWidthM,
        float gateAperture01,
        float upstreamHeadM,
        float tailwaterM,
        float siltChoke01)
    {
        if (!float.IsFinite(gateAperture01) || gateAperture01 <= 0.005f || upstreamHeadM <= 0.05f)
        {
            return 0.0f;
        }

        float maxGateHeightM = 1.35f;
        float openingHeight = maxGateHeightM * Math.Clamp(gateAperture01, 0.0f, 1.0f);
        float effHead = MathF.Max(0.0f, upstreamHeadM - (tailwaterM * 0.45f) - (openingHeight * 0.25f));
        if (effHead <= 0.01f)
        {
            return 0.0f;
        }

        float areaM2 = Math.Clamp(gateWidthM, 0.4f, 12.0f) * openingHeight;
        float siltFactor = 1.0f - (0.58f * Math.Clamp(siltChoke01, 0.0f, 1.0f));
        float speedMps = MathF.Sqrt(2.0f * GravityMs2 * effHead);
        return Math.Clamp(FloodGateUnderflowCoeff * areaM2 * speedMps * siltFactor, 0.0f, 180.0f);
    }

    /// <summary>
    /// Computes hydrostatic + sluice-hammer surge pressure load on the basalt weir crest in kPa.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCrestHydrostaticLoadKPa(float upstreamHeadM, float surgeImpulseKPa)
    {
        float safeHead = float.IsFinite(upstreamHeadM) ? Math.Clamp(upstreamHeadM, 0.0f, 14.0f) : 0.0f;
        float safeSurge = float.IsFinite(surgeImpulseKPa) ? Math.Clamp(surgeImpulseKPa, 0.0f, 200.0f) : 0.0f;
        float hydroKPa = (WaterDensityKgM3 * GravityMs2 * safeHead) * 0.001f;
        return hydroKPa + safeSurge;
    }

    // ------------------------------------------------------------------------
    // Fixed 60 Hz Simulation Update
    // ------------------------------------------------------------------------

    public RunestoneTideWeirSnapshotFrame Step(
        ulong tickIndex,
        VoxelWorld? voxelWorld = null,
        DfPressurizedHydrologyEngine? hydrology = null,
        CausalFluxBus? fluxBus = null,
        int hydrologyOffsetX = 0,
        int hydrologyOffsetY = 0,
        int hydrologyOffsetZ = 0)
    {
        return UpdateSimulation(
            tickIndex,
            FixedDeltaTime,
            voxelWorld,
            hydrology,
            fluxBus,
            hydrologyOffsetX,
            hydrologyOffsetY,
            hydrologyOffsetZ);
    }

    public RunestoneTideWeirSnapshotFrame UpdateSimulation(
        ulong tickIndex,
        float deltaTime = FixedDeltaTime,
        VoxelWorld? voxelWorld = null,
        DfPressurizedHydrologyEngine? hydrology = null,
        CausalFluxBus? fluxBus = null,
        int hydrologyOffsetX = 0,
        int hydrologyOffsetY = 0,
        int hydrologyOffsetZ = 0)
    {
        float dt = (float.IsFinite(deltaTime) && deltaTime > 0.0f)
            ? Math.Clamp(deltaTime, 0.001f, 0.05f)
            : FixedDeltaTime;

        fluxBus ??= _fluxBus;
        hydrology ??= _hydrology;
        if (hydrology == _hydrology && hydrologyOffsetX == 0 && hydrologyOffsetY == 0 && hydrologyOffsetZ == 0)
        {
            hydrologyOffsetX = _hydrologyOffsetX;
            hydrologyOffsetY = _hydrologyOffsetY;
            hydrologyOffsetZ = _hydrologyOffsetZ;
        }

        int activeCount = 0;
        int pondingCount = 0;
        int crestingCount = 0;
        int gateDischargingCount = 0;
        int surgingCount = 0;
        int siltChokedCount = 0;
        int strainedCount = 0;

        float totalDischarge = 0.0f;
        float sumUpstreamHead = 0.0f;
        float sumAperture = 0.0f;
        float sumSilt = 0.0f;
        float maxLoadKPa = 0.0f;
        float totalScourRate = 0.0f;
        float totalCisternReserve = 0.0f;
        float totalCisternCap = 0.0f;
        float totalDischarged = 0.0f;
        float totalSiltScoured = 0.0f;
        uint totalStrikes = 0u;
        int coupledVoxels = 0;
        int coupledDfCells = 0;

        RawMaterialProperties basaltProps = MaterialRegistry.GetProperties(MaterialId.RockBasalt);
        RawMaterialProperties siltProps = MaterialRegistry.GetProperties(MaterialId.SoilSilt);
        float siltDensityFactor = Math.Clamp(siltProps.SolidDensity / 1800.0f, 0.65f, 1.45f);

        Span<RunestoneTideWeirNode> nodes = _nodes.AsSpan(0, _weirCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref RunestoneTideWeirNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }
            activeCount++;

            if (node.ManualClearSiltRequested != 0)
            {
                node.ManualClearSiltRequested = 0;
                node.SiltCrestAccumulation01 = MathF.Max(0.0f, node.SiltCrestAccumulation01 - 0.65f);
            }

            // 1. Sample upstream reservoir head, tailwater, silt bed, and basalt integrity
            SampleWeirNeighborhood(
                in node,
                voxelWorld,
                hydrology,
                hydrologyOffsetX,
                hydrologyOffsetY,
                hydrologyOffsetZ,
                out float sampledHeadM,
                out float sampledTailwaterM,
                out float sampledSiltLoad01,
                out float inflowRechargeM3S,
                out float crestIntegrityScale,
                out int voxelsSampled,
                out int dfCellsSampled);

            float shockStrainKPa = 0.0f;
            if (fluxBus != null)
            {
                float hydroFlux = fluxBus.Sample(ComputeUpstreamPoolPosition(in node), CausalFluxKind.HydrologyPressure, tickIndex);
                if (float.IsFinite(hydroFlux) && hydroFlux > 0.0f)
                {
                    inflowRechargeM3S += MathF.Min(2.8f, hydroFlux * 0.24f);
                    sampledHeadM += MathF.Min(1.2f, hydroFlux * 0.08f);
                }

                float kineticShock = fluxBus.Sample(node.Position, CausalFluxKind.KineticShockwave, tickIndex);
                float seismic = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, tickIndex);
                float caveIn = fluxBus.Sample(node.Position, CausalFluxKind.StructuralCaveIn, tickIndex);
                float totalShock = (float.IsFinite(kineticShock) ? kineticShock : 0.0f) +
                                   (float.IsFinite(seismic) ? seismic : 0.0f) +
                                   (float.IsFinite(caveIn) ? caveIn * 1.4f : 0.0f);
                if (totalShock > 0.5f)
                {
                    shockStrainKPa = MathF.Min(90.0f, totalShock * 2.2f);
                    // Seismic tremors shake settled silt into suspension
                    sampledSiltLoad01 = Math.Clamp(sampledSiltLoad01 + MathF.Min(0.22f, totalShock * 0.02f), 0.0f, 1.0f);
                }
            }

            node.CoupledVoxelsSampled = voxelsSampled;
            node.CoupledDfCellsSampled = dfCellsSampled;
            coupledVoxels += voxelsSampled;
            coupledDfCells += dfCellsSampled;

            // Basalt structural shear capacity scaled by sampled masonry integrity
            float baseYieldKPa = MathF.Max(120.0f, basaltProps.ShearYield * 0.01f);
            node.BasaltShearCapacityKPa = baseYieldKPa * crestIntegrityScale;

            // 2. Counterweighted Flood-Gate Leaf Dynamics
            // High upstream overpressure can also push a spring-counterweighted gate open slightly if near crest limit
            float effectiveTargetAp = node.TargetGateAperture01;
            if (node.Kind == RunestoneWeirKind.AbyssalFloodGate && node.UpstreamHeadMeters > node.CrestElevationMeters * 1.55f)
            {
                float reliefLift = Math.Clamp((node.UpstreamHeadMeters - node.CrestElevationMeters * 1.55f) * 0.18f, 0.0f, 0.45f);
                effectiveTargetAp = MathF.Max(effectiveTargetAp, reliefLift);
            }

            float counterweightRate = 1.45f * (1.0f - (0.45f * node.SiltCrestAccumulation01));
            float apDelta = effectiveTargetAp - node.FloodGateAperture01;
            float maxStep = counterweightRate * dt;
            if (MathF.Abs(apDelta) <= maxStep)
            {
                node.FloodGateAperture01 = effectiveTargetAp;
            }
            else
            {
                node.FloodGateAperture01 += MathF.Sign(apDelta) * maxStep;
            }
            node.FloodGateAperture01 = Math.Clamp(node.FloodGateAperture01, 0.0f, 1.0f);
            node.CounterweightAngleRad = (node.FloodGateAperture01 - 0.5f) * 0.90f;

            // 3. Upstream Reservoir Cistern & Head Integration
            float poolFootprintM2 = MathF.Max(4.5f, node.CrestWidthMeters * 2.8f);
            node.CisternReserveM3 = Math.Clamp(
                node.CisternReserveM3 + (inflowRechargeM3S * dt),
                0.0f,
                node.CisternCapacityM3);

            float cisternTargetHeadM = (node.CisternReserveM3 / poolFootprintM2) * 0.42f;
            float combinedTargetHead = MathF.Max(sampledHeadM, cisternTargetHeadM);
            node.UpstreamHeadMeters += (combinedTargetHead - node.UpstreamHeadMeters) * Math.Clamp(1.35f * dt, 0.0f, 1.0f);
            node.UpstreamHeadMeters = Math.Clamp(node.UpstreamHeadMeters, 0.0f, 12.0f);

            node.DownstreamTailwaterMeters += (sampledTailwaterM - node.DownstreamTailwaterMeters) * Math.Clamp(1.1f * dt, 0.0f, 1.0f);
            node.DownstreamTailwaterMeters = Math.Clamp(node.DownstreamTailwaterMeters, 0.0f, 10.0f);

            node.OvertoppingHeadMeters = MathF.Max(0.0f, node.UpstreamHeadMeters - node.CrestElevationMeters);

            // 4. Torricelli Spillway Crest Discharge & Flood-Gate Underflow
            float crestQ = ComputeTorricelliCrestDischargeM3PerSec(
                node.NotchWidthMeters,
                node.CrestWidthMeters,
                node.OvertoppingHeadMeters,
                node.SiltCrestAccumulation01);

            float gateWidth = node.Kind == RunestoneWeirKind.AbyssalFloodGate
                ? node.CrestWidthMeters * 0.72f
                : node.NotchWidthMeters * 0.92f;
            float gateQ = ComputeFloodGateUnderflowM3PerSec(
                gateWidth,
                node.FloodGateAperture01,
                node.UpstreamHeadMeters,
                node.DownstreamTailwaterMeters,
                node.SiltCrestAccumulation01);

            // 5. Sluice-Hammer Waterwheel Charge & Surge Impulse
            node.SluiceHammerFatigueSlider01 = MathF.Max(0.0f, node.SluiceHammerFatigueSlider01 - (0.38f * dt));
            node.SluiceHammerImpulseKPa = MathF.Max(0.0f, node.SluiceHammerImpulseKPa - (24.0f * dt));

            float baseFlowQ = crestQ + gateQ;
            float wheelChargeGain = (baseFlowQ * 0.045f) + (node.OvertoppingHeadMeters * 0.065f);
            if (node.Kind == RunestoneWeirKind.SluiceHammerSpillway)
            {
                wheelChargeGain *= 1.45f;
            }
            node.SluiceHammerCharge01 = Math.Clamp(node.SluiceHammerCharge01 + (wheelChargeGain * dt), 0.0f, 1.0f);

            bool triggerHammer = false;
            if (node.ManualSluiceHammerRequested != 0)
            {
                node.ManualSluiceHammerRequested = 0;
                if (node.SluiceHammerFatigueSlider01 < 0.85f)
                {
                    triggerHammer = true;
                }
            }
            else if (node.AutoSluiceHammerEnabled != 0 &&
                     node.SluiceHammerCharge01 >= 0.98f &&
                     node.SluiceHammerFatigueSlider01 <= 0.12f &&
                     node.UpstreamHeadMeters >= 0.55f)
            {
                triggerHammer = true;
            }

            if (triggerHammer)
            {
                float headDrive = Math.Clamp(0.45f + (node.UpstreamHeadMeters * 0.28f), 0.45f, 1.45f);
                node.SluiceHammerImpulseKPa = Math.Clamp(SluiceHammerPeakImpulseKPa * headDrive, 18.0f, 96.0f);
                node.SluiceHammerCharge01 = 0.0f;
                node.SluiceHammerFatigueSlider01 = 0.88f;
                node.SluiceHammerStrikeCount++;

                if (fluxBus != null)
                {
                    Vector3 plungePos = ComputeOutfallPlungePosition(in node);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        plungePos,
                        Math.Clamp(node.SluiceHammerImpulseKPa * 0.18f, 2.5f, 18.0f),
                        9.0f,
                        tickIndex,
                        CausalFluxKind.KineticShockwave,
                        SourcePillarId));
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        plungePos,
                        Math.Clamp(node.SluiceHammerImpulseKPa * 0.22f, 3.0f, 22.0f),
                        10.5f,
                        tickIndex,
                        CausalFluxKind.HydrologyPressure,
                        SourcePillarId));
                }
            }

            float surgeBoostQ = node.SluiceHammerImpulseKPa > 0.5f
                ? (node.NotchWidthMeters * (node.SluiceHammerImpulseKPa * 0.065f))
                : 0.0f;

            float totalQ = Math.Clamp(baseFlowQ + surgeBoostQ, 0.0f, 240.0f);
            float actualVolumeM3 = MathF.Min(node.CisternReserveM3 + (node.UpstreamHeadMeters * poolFootprintM2 * 0.25f), totalQ * dt);
            float effectiveQ = actualVolumeM3 / dt;

            node.TorricelliDischargeM3PerSec = effectiveQ;
            node.CisternReserveM3 = MathF.Max(0.0f, node.CisternReserveM3 - (actualVolumeM3 * 0.55f));
            node.TotalDischargedM3 += actualVolumeM3;
            _outflowAccumM3[i] += actualVolumeM3;

            float crossSectionM2 = MathF.Max(0.35f, (node.NotchWidthMeters * MathF.Max(0.18f, node.OvertoppingHeadMeters)) + (gateWidth * node.FloodGateAperture01 * 1.15f));
            float torricelliSpeed = MathF.Sqrt(2.0f * GravityMs2 * MathF.Max(0.0f, node.UpstreamHeadMeters - node.DownstreamTailwaterMeters * 0.35f));
            float surgeSpeed = node.SluiceHammerImpulseKPa * 0.085f;
            node.SpillwayVelocityMps = Math.Clamp(MathF.Max(torricelliSpeed, effectiveQ / crossSectionM2) + surgeSpeed, 0.0f, 24.0f);

            node.HydrostaticLoadKPa = ComputeCrestHydrostaticLoadKPa(node.UpstreamHeadMeters, node.SluiceHammerImpulseKPa) + shockStrainKPa;

            // 6. Silt-Bed Deposition & High-Velocity Scouring
            float scourVelocityThreshold = hydrology != null ? hydrology.ErosionVelocityThreshold : 2.0f;
            float depVelocityThreshold = hydrology != null ? hydrology.DepositionVelocityThreshold : 0.5f;

            if (node.SpillwayVelocityMps >= scourVelocityThreshold || node.SluiceHammerImpulseKPa > 6.0f)
            {
                float excessVel = MathF.Max(0.25f, node.SpillwayVelocityMps - scourVelocityThreshold);
                float surgeMult = 1.0f + (node.SluiceHammerImpulseKPa * 0.08f);
                float scour01PerSec = Math.Clamp(0.065f * excessVel * surgeMult, 0.02f, 0.85f);
                float prevSilt = node.SiltCrestAccumulation01;
                node.SiltCrestAccumulation01 = MathF.Max(0.0f, node.SiltCrestAccumulation01 - (scour01PerSec * dt));

                float scouredFrac = MathF.Max(0.0f, prevSilt - node.SiltCrestAccumulation01);
                float scourKg = ((scouredFrac * 180.0f) + (excessVel * 2.4f * surgeMult * dt)) * siltDensityFactor;
                node.SiltScourRateKgPerSec = scourKg / dt;
                node.TotalSiltScouredKg += scourKg;
                _siltScourAccumKg[i] += scourKg;
            }
            else
            {
                node.SiltScourRateKgPerSec = 0.0f;
                if (node.UpstreamHeadMeters > 0.15f && node.SpillwayVelocityMps <= depVelocityThreshold + 0.6f)
                {
                    float settleRate = (0.008f + (sampledSiltLoad01 * 0.032f)) * (1.0f - Math.Clamp(node.SpillwayVelocityMps / MathF.Max(0.5f, scourVelocityThreshold), 0.0f, 0.9f));
                    node.SiltCrestAccumulation01 = Math.Clamp(node.SiltCrestAccumulation01 + (settleRate * dt), 0.0f, 1.0f);
                }
            }

            // 7. Couple to VoxelWorld, DfPressurizedHydrologyEngine, and CausalFluxBus
            if (voxelWorld != null && (tickIndex % 6UL) == 0UL)
            {
                CoupleWeirToVoxelWorld(
                    in node,
                    voxelWorld,
                    ref _outflowAccumM3[i],
                    ref _siltScourAccumKg[i]);
            }

            if (hydrology != null)
            {
                CoupleWeirToHydrology(
                    in node,
                    hydrology,
                    hydrologyOffsetX,
                    hydrologyOffsetY,
                    hydrologyOffsetZ);
            }

            if (fluxBus != null)
            {
                EmitWeirCausalFlux(in node, fluxBus, tickIndex, ref _fluxEmitAccum[i]);
            }

            // 8. Operational Status Classification
            if (node.StructuralLoadRatio01 >= StrainAlertThreshold01)
            {
                node.Status = RunestoneWeirStatus.StructuralStrained;
                strainedCount++;
            }
            else if (node.SluiceHammerImpulseKPa >= 8.0f)
            {
                node.Status = RunestoneWeirStatus.SluiceHammerSurging;
                surgingCount++;
            }
            else if (node.SiltCrestAccumulation01 >= SiltChokeThreshold01)
            {
                node.Status = RunestoneWeirStatus.SiltChoked;
                siltChokedCount++;
            }
            else if (gateQ >= 0.12f && node.FloodGateAperture01 >= 0.12f)
            {
                node.Status = RunestoneWeirStatus.FloodGateDischarging;
                gateDischargingCount++;
            }
            else if (node.OvertoppingHeadMeters > 0.02f && crestQ >= 0.04f)
            {
                node.Status = RunestoneWeirStatus.SpillwayCresting;
                crestingCount++;
            }
            else if (node.UpstreamHeadMeters >= 0.12f)
            {
                node.Status = RunestoneWeirStatus.Ponding;
                pondingCount++;
            }
            else
            {
                node.Status = RunestoneWeirStatus.DryPool;
            }

            totalDischarge += node.TorricelliDischargeM3PerSec;
            sumUpstreamHead += node.UpstreamHeadMeters;
            sumAperture += node.FloodGateAperture01;
            sumSilt += node.SiltCrestAccumulation01;
            if (node.HydrostaticLoadKPa > maxLoadKPa)
            {
                maxLoadKPa = node.HydrostaticLoadKPa;
            }
            totalScourRate += node.SiltScourRateKgPerSec;
            totalCisternReserve += node.CisternReserveM3;
            totalCisternCap += node.CisternCapacityM3;
            totalDischarged += node.TotalDischargedM3;
            totalSiltScoured += node.TotalSiltScouredKg;
            totalStrikes += node.SluiceHammerStrikeCount;
        }

        float meanAperture = activeCount > 0 ? sumAperture / activeCount : 0.0f;
        _latestFrame = new RunestoneTideWeirSnapshotFrame
        {
            MicroTickIndex = tickIndex,
            ActiveWeirCount = activeCount,
            PondingCount = pondingCount,
            CrestingCount = crestingCount,
            GateDischargingCount = gateDischargingCount,
            SurgingCount = surgingCount,
            SiltChokedCount = siltChokedCount,
            StrainedCount = strainedCount,
            TotalDischargeM3PerSec = totalDischarge,
            MeanUpstreamHeadMeters = activeCount > 0 ? sumUpstreamHead / activeCount : 0.0f,
            MeanGateAperture01 = meanAperture,
            MeanSiltCrest01 = activeCount > 0 ? sumSilt / activeCount : 0.0f,
            MaxHydrostaticLoadKPa = maxLoadKPa,
            TotalSiltScourKgPerSec = totalScourRate,
            TotalCisternReserveM3 = totalCisternReserve,
            TotalCisternCapacityM3 = totalCisternCap,
            TotalDischargedM3 = totalDischarged,
            TotalSiltScouredKg = totalSiltScoured,
            TotalSluiceHammerStrikes = totalStrikes,
            CoupledVoxelsStepped = coupledVoxels,
            CoupledDfCellsStepped = coupledDfCells
        };

        PublishSnapshotInternal(meanAperture);
        return _latestFrame;
    }

    public void CaptureSnapshot(RunestoneTideWeirSnapshot targetBuffer)
    {
        float meanAperture = ComputeMeanGateAperture();
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _weirCount), meanAperture);
    }

    private float ComputeMeanGateAperture()
    {
        int active = 0;
        float sum = 0.0f;
        for (int i = 0; i < _weirCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                active++;
                sum += _nodes[i].FloodGateAperture01;
            }
        }
        return active > 0 ? sum / active : 0.0f;
    }

    private void PublishSnapshotInternal(float meanGateAperture01)
    {
        _snapshotBufferIdx ^= 1;
        RunestoneTideWeirSnapshot next = _snapshotBuffers[_snapshotBufferIdx];
        next.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _weirCount), meanGateAperture01);
        _snapshotBuffer.Publish(next);
    }

    // ------------------------------------------------------------------------
    // Spatial Coupling (VoxelWorld, DfPressurizedHydrologyEngine, CausalFluxBus)
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeUpstreamPoolPosition(in RunestoneTideWeirNode node) =>
        node.Position - (node.FlowDirection * 2.10f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeSpillwayCenterPosition(in RunestoneTideWeirNode node) =>
        node.Position + new Vector3(0.0f, node.CrestElevationMeters * 0.5f, 0.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeOutfallPlungePosition(in RunestoneTideWeirNode node) =>
        node.Position + (node.FlowDirection * 2.40f);

    private static void SampleWeirNeighborhood(
        in RunestoneTideWeirNode node,
        VoxelWorld? voxelWorld,
        DfPressurizedHydrologyEngine? hydrology,
        int offsetX,
        int offsetY,
        int offsetZ,
        out float sampledHeadM,
        out float sampledTailwaterM,
        out float sampledSiltLoad01,
        out float inflowRechargeM3S,
        out float crestIntegrityScale,
        out int voxelsSampled,
        out int dfCellsSampled)
    {
        sampledHeadM = node.CrestElevationMeters * 0.92f;
        sampledTailwaterM = 0.20f;
        sampledSiltLoad01 = 0.14f;
        inflowRechargeM3S = 0.55f + (node.CrestWidthMeters * 0.16f);
        crestIntegrityScale = 1.0f;
        voxelsSampled = 0;
        dfCellsSampled = 0;

        Vector3 upPos = ComputeUpstreamPoolPosition(in node);
        Vector3 downPos = ComputeOutfallPlungePosition(in node);

        if (voxelWorld != null)
        {
            int ux = (int)MathF.Floor(upPos.X);
            int uy = (int)MathF.Floor(upPos.Y);
            int uz = (int)MathF.Floor(upPos.Z);

            int waterCellsUp = 0;
            float siltSum = 0.0f;
            int siltCount = 0;
            float maxWaterCol = 0.0f;

            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    float colWater = 0.0f;
                    for (int dy = 0; dy <= 3; dy++)
                    {
                        Voxel v = voxelWorld.GetVoxel(ux + dx, uy + dy, uz + dz);
                        voxelsSampled++;
                        if (v.IsFluid && MaterialRegistry.GetCategory(v.Material) == MaterialCategory.Liquid)
                        {
                            waterCellsUp++;
                            colWater += v.FluidSlider;
                        }
                        byte siltLvl = (byte)v.CustomData.MudSilt;
                        if (siltLvl > 0 || MaterialRegistry.GetCategory(v.Material) == MaterialCategory.Soil)
                        {
                            siltSum += Math.Clamp((siltLvl / 3.0f) + 0.25f, 0.0f, 1.0f);
                            siltCount++;
                        }
                    }
                    if (colWater > maxWaterCol)
                    {
                        maxWaterCol = colWater;
                    }
                }
            }

            // Sample weir abutment stone integrity at crest
            int wx = (int)MathF.Floor(node.Position.X);
            int wy = (int)MathF.Floor(node.Position.Y);
            int wz = (int)MathF.Floor(node.Position.Z);
            float strainAccum = 0.0f;
            int solidCrestBlocks = 0;
            for (int dy = 0; dy <= 1; dy++)
            {
                Voxel crestVox = voxelWorld.GetVoxel(wx, wy + dy, wz);
                voxelsSampled++;
                if (crestVox.IsSolid)
                {
                    solidCrestBlocks++;
                    strainAccum += crestVox.Sliders.StrainNormalized;
                }
            }
            if (solidCrestBlocks > 0)
            {
                float meanStrain = strainAccum / solidCrestBlocks;
                crestIntegrityScale = Math.Clamp(1.05f - (meanStrain * 0.55f), 0.35f, 1.10f);
            }

            if (waterCellsUp > 0)
            {
                sampledHeadM = MathF.Max(sampledHeadM, maxWaterCol + 0.85f);
                inflowRechargeM3S += waterCellsUp * 0.14f;
            }
            if (siltCount > 0)
            {
                sampledSiltLoad01 = Math.Clamp(siltSum / MathF.Max(1, siltCount), 0.05f, 1.0f);
            }

            int dxDown = (int)MathF.Floor(downPos.X);
            int dyDown = (int)MathF.Floor(downPos.Y);
            int dzDown = (int)MathF.Floor(downPos.Z);
            float downWater = 0.0f;
            for (int dy = 0; dy <= 2; dy++)
            {
                Voxel dv = voxelWorld.GetVoxel(dxDown, dyDown + dy, dzDown);
                voxelsSampled++;
                if (dv.IsFluid && MaterialRegistry.GetCategory(dv.Material) == MaterialCategory.Liquid)
                {
                    downWater += dv.FluidSlider;
                }
            }
            if (downWater > 0.0f)
            {
                sampledTailwaterM = Math.Clamp(downWater, 0.05f, 4.0f);
            }
        }

        if (hydrology != null)
        {
            int hxUp = (int)MathF.Floor(upPos.X) - offsetX;
            int hyUp = (int)MathF.Floor(upPos.Y) - offsetY;
            int hzUp = (int)MathF.Floor(upPos.Z) - offsetZ;
            for (int dy = 0; dy <= 2; dy++)
            {
                if (hydrology.TryGetCellSample(hxUp, hyUp + dy, hzUp, out DfPressurizedFluidCell upCell))
                {
                    dfCellsSampled++;
                    if (!upCell.IsSolid && upCell.HasFluid)
                    {
                        float cellDepthM = upCell.WaterDepth / 7.0f;
                        sampledHeadM = MathF.Max(sampledHeadM, dy + cellDepthM + 0.75f);
                        inflowRechargeM3S += upCell.VelocityMagnitude * 0.35f;
                    }
                    if (upCell.MudSilt > 0 || upCell.SuspendedSilt > 0)
                    {
                        float dfSilt = Math.Clamp((upCell.MudSilt / 3.0f) + (upCell.SuspendedSilt * 0.05f), 0.0f, 1.0f);
                        sampledSiltLoad01 = MathF.Max(sampledSiltLoad01, dfSilt);
                    }
                }
            }

            int hxDown = (int)MathF.Floor(downPos.X) - offsetX;
            int hyDown = (int)MathF.Floor(downPos.Y) - offsetY;
            int hzDown = (int)MathF.Floor(downPos.Z) - offsetZ;
            if (hydrology.TryGetCellSample(hxDown, hyDown, hzDown, out DfPressurizedFluidCell downCell))
            {
                dfCellsSampled++;
                if (!downCell.IsSolid && downCell.HasFluid)
                {
                    sampledTailwaterM = MathF.Max(sampledTailwaterM, downCell.WaterDepth / 7.0f);
                }
            }
        }
    }

    private static void CoupleWeirToVoxelWorld(
        in RunestoneTideWeirNode node,
        VoxelWorld voxelWorld,
        ref float outflowAccumM3,
        ref float siltScourAccumKg)
    {
        // 1. Scour mud-silt from upstream & spillway apron voxels when surge/discharge scours the bed
        if (siltScourAccumKg >= 2.5f)
        {
            Vector3 upPos = ComputeUpstreamPoolPosition(in node);
            int ux = (int)MathF.Floor(upPos.X);
            int uy = (int)MathF.Floor(upPos.Y);
            int uz = (int)MathF.Floor(upPos.Z);
            bool scouredAny = false;

            for (int dz = -1; dz <= 1 && !scouredAny; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Voxel v = voxelWorld.GetVoxel(ux + dx, uy, uz + dz);
                    byte siltLvl = (byte)v.CustomData.MudSilt;
                    if (siltLvl > 0)
                    {
                        byte nextSilt = (byte)(siltLvl - 1);
                        voxelWorld.SetVoxel(ux + dx, uy, uz + dz, v.WithMudSiltLevel(nextSilt));
                        scouredAny = true;
                        break;
                    }
                }
            }

            siltScourAccumKg = scouredAny
                ? MathF.Max(0.0f, siltScourAccumKg - 2.5f)
                : MathF.Min(siltScourAccumKg, 10.0f);
        }

        // 2. Discharge spillway & flood-gate water into downstream plunge voxel
        if (outflowAccumM3 >= 0.08f)
        {
            Vector3 outfall = ComputeOutfallPlungePosition(in node);
            int ox = (int)MathF.Floor(outfall.X);
            int oy = (int)MathF.Floor(outfall.Y);
            int oz = (int)MathF.Floor(outfall.Z);

            byte addVol = (byte)Math.Clamp((int)(outflowAccumM3 * 110.0f), 14, 96);
            Voxel outVox = voxelWorld.GetVoxel(ox, oy, oz);
            if (outVox.IsAir)
            {
                voxelWorld.SetVoxel(ox, oy, oz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    Voxel.StandardRoomTemperatureK,
                    0,
                    fluidVolume: addVol));
                outflowAccumM3 = MathF.Max(0.0f, outflowAccumM3 - 0.08f);
            }
            else if (outVox.Material == MaterialId.LiquidWater && outVox.FluidVolume < 245)
            {
                byte nextVol = (byte)Math.Min(255, outVox.FluidVolume + addVol);
                voxelWorld.SetVoxel(ox, oy, oz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    outVox.TemperatureK,
                    outVox.Bioluminescence,
                    fluidVolume: nextVol));
                outflowAccumM3 = MathF.Max(0.0f, outflowAccumM3 - 0.08f);
            }
            else
            {
                outflowAccumM3 = MathF.Min(outflowAccumM3, 1.5f);
            }
        }
    }

    private static void CoupleWeirToHydrology(
        in RunestoneTideWeirNode node,
        DfPressurizedHydrologyEngine hydrology,
        int offsetX,
        int offsetY,
        int offsetZ)
    {
        if (node.TorricelliDischargeM3PerSec <= 0.06f && node.SluiceHammerImpulseKPa <= 1.0f)
        {
            return;
        }

        Vector3 outfall = ComputeOutfallPlungePosition(in node);
        int hx = (int)MathF.Floor(outfall.X) - offsetX;
        int hy = (int)MathF.Floor(outfall.Y) - offsetY;
        int hz = (int)MathF.Floor(outfall.Z) - offsetZ;
        if (!hydrology.InBounds(hx, hy, hz))
        {
            return;
        }

        ref DfPressurizedFluidCell cell = ref hydrology.GetCell(hx, hy, hz);
        if (cell.IsSolid)
        {
            return;
        }

        byte addDepth = node.TorricelliDischargeM3PerSec > 2.2f ? (byte)2 : (byte)1;
        hydrology.AddWater(hx, hy, hz, addDepth);

        float velMag = Math.Clamp(node.SpillwayVelocityMps, 0.45f, 16.0f);
        cell.FlowVelocityX = node.FlowDirection.X * velMag;
        cell.FlowVelocityZ = node.FlowDirection.Z * velMag;
        cell.FlowVelocityY = -0.45f;
        cell.PressureHeadKPa = Math.Clamp(
            MathF.Max(cell.PressureHeadKPa, node.HydrostaticLoadKPa * 0.72f),
            0.0f,
            1500.0f);

        // Sluice-hammer surges & high spillway velocities scour settled silt into suspension
        if (node.SiltScourRateKgPerSec > 0.25f)
        {
            if (cell.MudSilt > 0)
            {
                cell.MudSilt--;
            }
            if (cell.SuspendedSilt < 24)
            {
                cell.SuspendedSilt++;
            }
        }
    }

    private static void EmitWeirCausalFlux(
        in RunestoneTideWeirNode node,
        CausalFluxBus fluxBus,
        ulong tickIndex,
        ref float fluxAccum)
    {
        if (node.TorricelliDischargeM3PerSec < 0.08f)
        {
            return;
        }

        fluxAccum += (0.4f + (node.TorricelliDischargeM3PerSec * 0.35f)) * FixedDeltaTime;
        if (fluxAccum >= 0.28f)
        {
            fluxAccum -= 0.28f;
            Vector3 outfall = ComputeOutfallPlungePosition(in node);
            fluxBus.Emit(CausalFluxQuantum.Create(
                outfall,
                Math.Clamp(0.60f + (node.TorricelliDischargeM3PerSec * 0.55f), 0.5f, 12.0f),
                6.5f,
                tickIndex,
                CausalFluxKind.HydrologyPressure,
                SourcePillarId));
        }
    }
}
