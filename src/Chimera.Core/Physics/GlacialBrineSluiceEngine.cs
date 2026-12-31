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
/// Dwarven sluice-gate discipline governing brine intake opening and rime-breaker operation.
/// Backed by <see cref="byte"/> for blittable unmanaged struct layout.
/// </summary>
public enum GlacialBrineSluiceGateDiscipline : byte
{
    SealedShut = 0,
    ThrottledWeir = 1,
    FullFlume = 2,
    BrineSurgeFlush = 3,
    RimeBreakerPulse = 4
}

/// <summary>
/// Density-sorted ore-slurry charge fed down a <see cref="GlacialBrineSluiceNode"/> riffled flume.
/// </summary>
public enum GlacialBrineOreGrade : byte
{
    IronSilt = 0,
    CopperTailings = 1,
    SilverGalena = 2,
    MithrilWash = 3,
    GoldPlacer = 4
}

/// <summary>
/// Observed hydraulic, freezing, and shear state of a <see cref="GlacialBrineSluiceNode"/>.
/// </summary>
public enum GlacialBrineSluiceStatus : byte
{
    Dormant = 0,
    FlowingSorting = 1,
    RimeWeirJamming = 2,
    SpillwayFrozen = 3,
    RimeShearBreakaway = 4,
    ThermalSinkActive = 5
}

/// <summary>
/// Unmanaged spillway brine cascade and rime-shard burst plume emitted by an active sluice.
/// Pure C#, 4-byte packed for zero-GC snapshot transport.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GlacialBrineSpillwayPlume
{
    public uint SluiceId;
    public Vector3 SpillwayLipPos;
    public Vector3 PlumeImpactPos;
    public float SpillwayFlowLps;
    public float RimeShardBurst01;
    public float SlurryTurbidity01;
    public float StreamVelocityMps;
    public float StreamWidthMeters;
    public GlacialBrineOreGrade OreGrade;
    public byte IsActive;
    public byte IsShearBreakawayBurst;
    public byte Reserved;
}

/// <summary>
/// Unmanaged rime-crust shear breakaway or spillway freeze-lock event emitted by
/// <see cref="GlacialBrineSluiceEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GlacialBrineShearEvent
{
    public uint SluiceId;
    public Vector3 WorldPosition;
    public float ShearedRimeMassKg;
    public float PeakShearStressKPa;
    public float ReleasedSurgeLps;
    public ulong MicroTickIndex;
    public byte IsSpillwayFreezeLock;
    public byte IsRimeBreakaway;
    public ushort Reserved;
}

/// <summary>
/// Unmanaged dwarven Glacial Brine Sluice state.
/// Models brine-chilled sluice gates, rime-ice weir freeze-jamming, density-sorted ore-slurry
/// flume transport, sub-zero brine spillway freezing, rime-crust shear breakaway, and
/// frost-chill thermal sink coupling with zero steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GlacialBrineSluiceNode
{
    public uint SluiceId;
    public Vector3 Position;
    public float FacingYawRad;
    public Vector3 IntakePos;
    public Vector3 WeirCrestPos;
    public Vector3 SpillwayLipPos;

    // Channel & colligative brine state
    public float ChannelLengthMeters;
    public float ChannelWidthMeters;
    public float SluiceSlopeRad;
    public float SalinityMassFrac01;
    public float BrineTempK;
    public float BrineFreezePointK;
    public float BrineDensityKgM3;
    public float AmbientVoxelTempK;

    // Brine-chilled sluice gate
    public float GateOpening01;
    public float TargetGateOpening01;
    public float GateSealFrost01;
    public float GateScrewTorqueNm;
    public float RimeJamResistanceNm;
    public float HeadWaterDepth01;
    public float SluiceFlowLps;
    public float JetVelocityMps;

    // Rime-ice weir freeze-jamming
    public float WeirCrestHeight01;
    public float WeirRimeThickness01;
    public float WeirFreezeJam01;
    public float EffectiveWeirPass01;
    public float WeirOverflowLps;

    // Density-sorted ore-slurry flume transport
    public float SlurryFeedRateKgPerSec;
    public float OreDensityKgM3;
    public float SlurryViscosityPaS;
    public float RiffleTrapEfficiency01;
    public float BedSlurryLoad01;
    public float DenseSiltSortingRatio01;
    public float HeavyOreRecoveredKg;
    public float LightGangueTailingKg;
    public float TotalOreSortedKg;

    // Sub-zero brine spillway freezing
    public float SpillwayLengthMeters;
    public float SpillwayFlowLps;
    public float SpillwayIceSheet01;
    public float SpillwayIceMassKg;
    public float SpillwayFreezeProgress01;

    // Rime-crust shear breakaway
    public float RimeCrustShearStressKPa;
    public float RimeCrustYieldThresholdKPa;
    public float ShearBreakawayPulse01;
    public float TotalRimeShearedKg;
    public uint BreakawayCount;
    public float BrineFlushCooldownSec;

    // Frost-chill thermal sink
    public float FrostChillSinkWatts;
    public float HeatExtractedKj;
    public float LocalThermalSinkRadiusM;
    public float SubTickBrineTransferLiters;

    // Coupling & discrete discipline flags
    public int CoupledVoxelsCount;
    public int CoupledDfCellsCount;
    public GlacialBrineSluiceGateDiscipline GateDiscipline;
    public GlacialBrineOreGrade OreGrade;
    public GlacialBrineSluiceStatus Status;
    public byte HasHydrologyLink;
    public byte HasVoxelBrineLink;
    public byte ShearBreakawayActive;
    public byte IsActive;

    /// <summary>Brine temperature in degrees Celsius.</summary>
    public readonly float BrineTempC => SimulationConstants.KelvinToCelsius(BrineTempK);

    /// <summary>Colligative brine freezing point in degrees Celsius.</summary>
    public readonly float BrineFreezePointC => SimulationConstants.KelvinToCelsius(BrineFreezePointK);

    /// <summary>Sub-zero freeze margin in Kelvin/Celsius (negative when supercooled below freeze point).</summary>
    public readonly float FreezeMarginC => BrineTempK - BrineFreezePointK;

    /// <summary>True when rime ice has choked the weir throat past the operational jam threshold.</summary>
    public readonly bool IsWeirFrozenJammed =>
        IsActive != 0 && WeirFreezeJam01 >= GlacialBrineSluiceEngine.WeirJamThreshold01;

    /// <summary>True when the spillway apron has frozen shut.</summary>
    public readonly bool IsSpillwayFrozen =>
        IsActive != 0 && SpillwayIceSheet01 >= GlacialBrineSluiceEngine.SpillwayFrozenThreshold01;
}

/// <summary>
/// Unmanaged aggregate frame summary emitted once per 60 Hz micro-tick by <see cref="GlacialBrineSluiceEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GlacialBrineSluiceSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveSluiceCount;
    public int FlowingCount;
    public int WeirJammedCount;
    public int SpillwayFrozenCount;
    public int ShearBreakawayCount;
    public int ActivePlumeCount;
    public int ShearEventCount;
    public float MeanBrineTempK;
    public float MeanWeirRime01;
    public float MeanSpillwayIce01;
    public float TotalSluiceFlowLps;
    public float TotalHeavyOreRecoveredKg;
    public float TotalFrostChillSinkWatts;
    public float TotalHeatExtractedKj;
    public float TotalRimeShearedKg;
    public int CoupledVoxelsStepped;
    public int CoupledDfCellsStepped;
}

/// <summary>
/// Preallocated reference-type snapshot exchanged lock-free through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class GlacialBrineSluiceSnapshot
{
    public bool Initialized;
    public GlacialBrineSluiceSnapshotFrame Frame;
    public readonly GlacialBrineSluiceNode[] Sluices =
        new GlacialBrineSluiceNode[GlacialBrineSluiceEngine.MaxSluices];
    public readonly GlacialBrineSpillwayPlume[] Plumes =
        new GlacialBrineSpillwayPlume[GlacialBrineSluiceEngine.MaxPlumes];
    public int SluiceCount;
    public int PlumeCount;

    public void CopyFrom(
        in GlacialBrineSluiceSnapshotFrame frame,
        ReadOnlySpan<GlacialBrineSluiceNode> sourceSluices,
        ReadOnlySpan<GlacialBrineSpillwayPlume> sourcePlumes)
    {
        Initialized = true;
        Frame = frame;

        int sCount = Math.Min(sourceSluices.Length, Sluices.Length);
        sourceSluices.Slice(0, sCount).CopyTo(Sluices);
        SluiceCount = sCount;

        int pCount = Math.Min(sourcePlumes.Length, Plumes.Length);
        sourcePlumes.Slice(0, pCount).CopyTo(Plumes);
        PlumeCount = pCount;
    }
}

/// <summary>
/// Pure C# 60 Hz deterministic dwarven Glacial Brine Sluice engine.
/// Simulates brine-chilled sluice gates, rime-ice weir freeze-jamming, density-sorted ore-slurry
/// flume transport, sub-zero brine spillway freezing, rime-crust shear breakaway, and
/// frost-chill thermal sinks coupled to <see cref="VoxelWorld"/>, <see cref="DfPressurizedHydrologyEngine"/>,
/// <see cref="UnifiedPotentialField"/>, and <see cref="CausalFluxBus"/>.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class GlacialBrineSluiceEngine
{
    public const int MaxSluices = 16;
    public const int MaxPlumes = 16;
    public const int MaxShearEvents = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float GravityMps2 = 9.81f;
    public const float FreshWaterFreezeTempK = 273.15f;
    public const float EutecticBrineTempK = 252.05f; // -21.1 C eutectic NaCl brine
    public const float DefaultBrineTempK = 263.15f;   // -10.0 C chilled brine
    public const float AmbientGlacialTempK = 261.15f; // -12.0 C glacial vault
    public const float MinTempK = 230.0f;
    public const float MaxTempK = 350.0f;

    public const float DefaultSalinityMassFrac01 = 0.21f;
    public const float MaxSalinityMassFrac01 = 0.26f;
    public const float DefaultChannelLengthMeters = 7.20f;
    public const float MinChannelLengthMeters = 3.50f;
    public const float MaxChannelLengthMeters = 16.00f;
    public const float DefaultChannelWidthMeters = 1.15f;
    public const float MinChannelWidthMeters = 0.55f;
    public const float MaxChannelWidthMeters = 2.60f;
    public const float DefaultSluiceSlopeRad = 0.14f;
    public const float DefaultSlurryFeedKgPerSec = 3.40f;

    public const float WeirJamThreshold01 = 0.58f;
    public const float SpillwayFrozenThreshold01 = 0.72f;
    public const float RimeShearBaseYieldKPa = 18.0f;

    private const byte FluxSourcePillarId = 25;

    private readonly GlacialBrineSluiceNode[] _sluices = new GlacialBrineSluiceNode[MaxSluices];
    private readonly GlacialBrineSpillwayPlume[] _plumes = new GlacialBrineSpillwayPlume[MaxPlumes];
    private readonly GlacialBrineShearEvent[] _shearEvents = new GlacialBrineShearEvent[MaxShearEvents];

    private int _sluiceCount;
    private int _plumeCount;
    private int _shearEventCount;
    private uint _nextSluiceId = 1u;
    private GlacialBrineSluiceSnapshotFrame _latestFrame;

    private readonly GlacialBrineSluiceSnapshot _backBufferA = new();
    private readonly GlacialBrineSluiceSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<GlacialBrineSluiceSnapshot> _snapshotBuffer;
    private bool _useBufferA;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private DfPressurizedHydrologyEngine? _hydrology;
    private int _hydrologyOffsetX;
    private int _hydrologyOffsetY;
    private int _hydrologyOffsetZ;

    public GlacialBrineSluiceEngine()
    {
        _backBufferA.Initialized = true;
        _snapshotBuffer = new DoubleBufferedSnapshot<GlacialBrineSluiceSnapshot>(_backBufferA);
    }

    public int SluiceCount => _sluiceCount;
    public int PlumeCount => _plumeCount;
    public int ShearEventCount => _shearEventCount;
    public ref readonly GlacialBrineSluiceSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<GlacialBrineSluiceNode> Sluices => _sluices.AsSpan(0, _sluiceCount);
    public ReadOnlySpan<GlacialBrineSpillwayPlume> Plumes => _plumes.AsSpan(0, _plumeCount);
    public DoubleBufferedSnapshot<GlacialBrineSluiceSnapshot> SnapshotBuffer => _snapshotBuffer;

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
        Array.Clear(_sluices, 0, _sluices.Length);
        Array.Clear(_plumes, 0, _plumes.Length);
        Array.Clear(_shearEvents, 0, _shearEvents.Length);
        _sluiceCount = 0;
        _plumeCount = 0;
        _shearEventCount = 0;
        _nextSluiceId = 1u;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<GlacialBrineSluiceNode>.Empty,
            ReadOnlySpan<GlacialBrineSpillwayPlume>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<GlacialBrineSluiceNode>.Empty,
            ReadOnlySpan<GlacialBrineSpillwayPlume>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterSluice(
        Vector3 position,
        float facingYawRad = 0.0f,
        float channelLengthMeters = DefaultChannelLengthMeters,
        float channelWidthMeters = DefaultChannelWidthMeters,
        float sluiceSlopeRad = DefaultSluiceSlopeRad,
        float salinityMassFrac01 = DefaultSalinityMassFrac01,
        float initialBrineTempK = DefaultBrineTempK,
        GlacialBrineOreGrade oreGrade = GlacialBrineOreGrade.MithrilWash,
        GlacialBrineSluiceGateDiscipline gateDiscipline = GlacialBrineSluiceGateDiscipline.FullFlume,
        float initialWeirRime01 = 0.16f)
    {
        if (!IsFiniteVector(position) || _sluiceCount >= MaxSluices) return 0u;

        float safeYaw = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f;
        float safeLen = float.IsFinite(channelLengthMeters)
            ? Math.Clamp(channelLengthMeters, MinChannelLengthMeters, MaxChannelLengthMeters)
            : DefaultChannelLengthMeters;
        float safeWidth = float.IsFinite(channelWidthMeters)
            ? Math.Clamp(channelWidthMeters, MinChannelWidthMeters, MaxChannelWidthMeters)
            : DefaultChannelWidthMeters;
        float safeSlope = float.IsFinite(sluiceSlopeRad)
            ? Math.Clamp(sluiceSlopeRad, 0.03f, 0.42f)
            : DefaultSluiceSlopeRad;
        float safeSalinity = float.IsFinite(salinityMassFrac01)
            ? Math.Clamp(salinityMassFrac01, 0.0f, MaxSalinityMassFrac01)
            : DefaultSalinityMassFrac01;
        float safeTempK = float.IsFinite(initialBrineTempK)
            ? Math.Clamp(initialBrineTempK, MinTempK, MaxTempK)
            : DefaultBrineTempK;
        float safeRime = float.IsFinite(initialWeirRime01)
            ? Math.Clamp(initialWeirRime01, 0.0f, 1.0f)
            : 0.16f;

        GetOrientedForward(safeYaw, out float fwdX, out float fwdZ);
        float dropY = MathF.Sin(safeSlope) * safeLen;
        float spillwayLen = MathF.Max(1.8f, safeLen * 0.34f);

        Vector3 intakePos = position + new Vector3(fwdX * 0.45f, 0.25f, fwdZ * 0.45f);
        Vector3 weirPos = position + new Vector3(fwdX * (safeLen * 0.68f), 0.10f - (dropY * 0.68f), fwdZ * (safeLen * 0.68f));
        Vector3 lipPos = position + new Vector3(fwdX * safeLen, -dropY, fwdZ * safeLen);

        float targetOpen = DisciplineToDefaultOpening(gateDiscipline);
        float freezePointK = ComputeBrineFreezePointK(safeSalinity);
        float brineDensity = ComputeBrineDensityKgM3(safeSalinity, safeTempK);
        float oreDensity = GetOreGradeDensityKgM3(oreGrade);

        uint id = _nextSluiceId++;
        ref GlacialBrineSluiceNode node = ref _sluices[_sluiceCount++];
        node = new GlacialBrineSluiceNode
        {
            SluiceId = id,
            Position = position,
            FacingYawRad = safeYaw,
            IntakePos = intakePos,
            WeirCrestPos = weirPos,
            SpillwayLipPos = lipPos,

            ChannelLengthMeters = safeLen,
            ChannelWidthMeters = safeWidth,
            SluiceSlopeRad = safeSlope,
            SalinityMassFrac01 = safeSalinity,
            BrineTempK = safeTempK,
            BrineFreezePointK = freezePointK,
            BrineDensityKgM3 = brineDensity,
            AmbientVoxelTempK = AmbientGlacialTempK,

            GateOpening01 = targetOpen,
            TargetGateOpening01 = targetOpen,
            GateSealFrost01 = safeRime * 0.45f,
            GateScrewTorqueNm = 260.0f,
            RimeJamResistanceNm = safeRime * 180.0f,
            HeadWaterDepth01 = 0.78f,
            SluiceFlowLps = 0.0f,
            JetVelocityMps = 0.0f,

            WeirCrestHeight01 = 0.36f,
            WeirRimeThickness01 = safeRime,
            WeirFreezeJam01 = safeRime * 0.55f,
            EffectiveWeirPass01 = Math.Clamp(1.0f - (safeRime * 0.55f), 0.05f, 1.0f),
            WeirOverflowLps = 0.0f,

            SlurryFeedRateKgPerSec = DefaultSlurryFeedKgPerSec,
            OreDensityKgM3 = oreDensity,
            SlurryViscosityPaS = 0.0024f,
            RiffleTrapEfficiency01 = 0.76f,
            BedSlurryLoad01 = 0.32f,
            DenseSiltSortingRatio01 = 0.0f,
            HeavyOreRecoveredKg = 0.0f,
            LightGangueTailingKg = 0.0f,
            TotalOreSortedKg = 0.0f,

            SpillwayLengthMeters = spillwayLen,
            SpillwayFlowLps = 0.0f,
            SpillwayIceSheet01 = safeRime * 0.30f,
            SpillwayIceMassKg = safeRime * 24.0f,
            SpillwayFreezeProgress01 = 0.0f,

            RimeCrustShearStressKPa = 4.0f,
            RimeCrustYieldThresholdKPa = RimeShearBaseYieldKPa + (safeRime * 42.0f),
            ShearBreakawayPulse01 = 0.0f,
            TotalRimeShearedKg = 0.0f,
            BreakawayCount = 0u,
            BrineFlushCooldownSec = 0.0f,

            FrostChillSinkWatts = 0.0f,
            HeatExtractedKj = 0.0f,
            LocalThermalSinkRadiusM = 5.5f + (safeWidth * 1.4f),
            SubTickBrineTransferLiters = 0.0f,

            CoupledVoxelsCount = 0,
            CoupledDfCellsCount = 0,
            GateDiscipline = gateDiscipline,
            OreGrade = oreGrade,
            Status = gateDiscipline == GlacialBrineSluiceGateDiscipline.SealedShut
                ? GlacialBrineSluiceStatus.Dormant
                : GlacialBrineSluiceStatus.FlowingSorting,
            HasHydrologyLink = 0,
            HasVoxelBrineLink = 0,
            ShearBreakawayActive = 0,
            IsActive = 1
        };

        return id;
    }

    public bool TryGetSluice(uint sluiceId, out GlacialBrineSluiceNode node)
    {
        for (int i = 0; i < _sluiceCount; i++)
        {
            if (_sluices[i].IsActive != 0 && _sluices[i].SluiceId == sluiceId)
            {
                node = _sluices[i];
                return true;
            }
        }

        node = default;
        return false;
    }

    public bool SetGateDiscipline(uint sluiceId, GlacialBrineSluiceGateDiscipline discipline)
    {
        int idx = FindSluiceIndex(sluiceId);
        if (idx < 0) return false;

        ref GlacialBrineSluiceNode s = ref _sluices[idx];
        s.GateDiscipline = discipline;
        s.TargetGateOpening01 = DisciplineToDefaultOpening(discipline);

        if (discipline == GlacialBrineSluiceGateDiscipline.BrineSurgeFlush)
        {
            s.BrineFlushCooldownSec = MathF.Max(s.BrineFlushCooldownSec, 2.5f);
        }
        else if (discipline == GlacialBrineSluiceGateDiscipline.RimeBreakerPulse)
        {
            TriggerRimeShearBreakawayInternal(ref s);
        }

        return true;
    }

    public bool SetGateOpening(uint sluiceId, float targetOpening01)
    {
        if (!float.IsFinite(targetOpening01)) return false;
        int idx = FindSluiceIndex(sluiceId);
        if (idx < 0) return false;

        ref GlacialBrineSluiceNode s = ref _sluices[idx];
        s.TargetGateOpening01 = Math.Clamp(targetOpening01, 0.0f, 1.0f);
        s.GateDiscipline = s.TargetGateOpening01 <= 0.02f
            ? GlacialBrineSluiceGateDiscipline.SealedShut
            : (s.TargetGateOpening01 < 0.55f
                ? GlacialBrineSluiceGateDiscipline.ThrottledWeir
                : GlacialBrineSluiceGateDiscipline.FullFlume);
        return true;
    }

    public bool SetSalinity(uint sluiceId, float salinityMassFrac01)
    {
        if (!float.IsFinite(salinityMassFrac01)) return false;
        int idx = FindSluiceIndex(sluiceId);
        if (idx < 0) return false;

        ref GlacialBrineSluiceNode s = ref _sluices[idx];
        s.SalinityMassFrac01 = Math.Clamp(salinityMassFrac01, 0.0f, MaxSalinityMassFrac01);
        s.BrineFreezePointK = ComputeBrineFreezePointK(s.SalinityMassFrac01);
        s.BrineDensityKgM3 = ComputeBrineDensityKgM3(s.SalinityMassFrac01, s.BrineTempK);
        return true;
    }

    public bool SetOreGrade(uint sluiceId, GlacialBrineOreGrade grade)
    {
        int idx = FindSluiceIndex(sluiceId);
        if (idx < 0) return false;

        ref GlacialBrineSluiceNode s = ref _sluices[idx];
        s.OreGrade = grade;
        s.OreDensityKgM3 = GetOreGradeDensityKgM3(grade);
        return true;
    }

    public bool SetSlurryFeedRate(uint sluiceId, float feedKgPerSec)
    {
        if (!float.IsFinite(feedKgPerSec)) return false;
        int idx = FindSluiceIndex(sluiceId);
        if (idx < 0) return false;

        _sluices[idx].SlurryFeedRateKgPerSec = Math.Clamp(feedKgPerSec, 0.0f, 24.0f);
        return true;
    }

    public bool TriggerRimeShearBreakaway(uint sluiceId)
    {
        int idx = FindSluiceIndex(sluiceId);
        if (idx < 0) return false;

        TriggerRimeShearBreakawayInternal(ref _sluices[idx]);
        return true;
    }

    public bool ApplyBrineFlush(uint sluiceId)
    {
        int idx = FindSluiceIndex(sluiceId);
        if (idx < 0) return false;

        ref GlacialBrineSluiceNode s = ref _sluices[idx];
        s.BrineFlushCooldownSec = 3.0f;
        s.GateDiscipline = GlacialBrineSluiceGateDiscipline.BrineSurgeFlush;
        s.TargetGateOpening01 = 1.0f;
        s.SalinityMassFrac01 = MathF.Max(s.SalinityMassFrac01, 0.22f);
        s.BrineFreezePointK = ComputeBrineFreezePointK(s.SalinityMassFrac01);
        return true;
    }

    public float HarvestRecoveredOre(uint sluiceId)
    {
        int idx = FindSluiceIndex(sluiceId);
        if (idx < 0) return 0.0f;

        float harvested = _sluices[idx].HeavyOreRecoveredKg;
        _sluices[idx].HeavyOreRecoveredKg = 0.0f;
        return harvested;
    }

    public int DrainShearEvents(Span<GlacialBrineShearEvent> destination)
    {
        int count = Math.Min(_shearEventCount, destination.Length);
        if (count > 0)
        {
            _shearEvents.AsSpan(0, count).CopyTo(destination);
        }

        _shearEventCount = 0;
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

        Span<GlacialBrineSluiceNode> sluices = _sluices.AsSpan(0, _sluiceCount);
        _plumeCount = 0;
        _shearEventCount = 0;

        int activeCount = 0;
        int flowingCount = 0;
        int weirJammedCount = 0;
        int spillwayFrozenCount = 0;
        int shearBreakawayCount = 0;
        float sumBrineTempK = 0.0f;
        float sumWeirRime01 = 0.0f;
        float sumSpillwayIce01 = 0.0f;
        float totalFlowLps = 0.0f;
        float totalOreKg = 0.0f;
        float totalSinkWatts = 0.0f;
        float totalHeatKj = 0.0f;
        float totalShearedKg = 0.0f;
        int totalVoxels = 0;
        int totalDfCells = 0;

        for (int i = 0; i < sluices.Length; i++)
        {
            ref GlacialBrineSluiceNode s = ref sluices[i];
            if (s.IsActive == 0) continue;
            activeCount++;

            // 1. Sample VoxelWorld & DfPressurizedHydrologyEngine at intake, weir, and spillway
            int inVx = (int)MathF.Floor(s.IntakePos.X);
            int inVy = (int)MathF.Floor(s.IntakePos.Y);
            int inVz = (int)MathF.Floor(s.IntakePos.Z);
            int weirVx = (int)MathF.Floor(s.WeirCrestPos.X);
            int weirVy = (int)MathF.Floor(s.WeirCrestPos.Y);
            int weirVz = (int)MathF.Floor(s.WeirCrestPos.Z);
            int lipVx = (int)MathF.Floor(s.SpillwayLipPos.X);
            int lipVy = (int)MathF.Floor(s.SpillwayLipPos.Y);
            int lipVz = (int)MathF.Floor(s.SpillwayLipPos.Z);

            float sampledHead01 = s.HeadWaterDepth01;
            float sampledAmbientTempK = AmbientGlacialTempK;
            float externalHeadKPa = 0.0f;
            float sampledSilt01 = 0.14f;
            bool linkedHydro = false;
            bool hasVoxelBrine = false;

            if (hydrology != null)
            {
                int hx = inVx - hydrologyOffsetX;
                int hy = inVy - hydrologyOffsetY;
                int hz = inVz - hydrologyOffsetZ;
                if (hydrology.TryGetCellSample(hx, hy, hz, out DfPressurizedFluidCell hCell))
                {
                    linkedHydro = true;
                    sampledHead01 = Math.Clamp(hCell.WaterDepth / 7.0f, 0.08f, 1.0f);
                    externalHeadKPa = MathF.Max(0.0f, hCell.PressureHeadKPa);
                    sampledSilt01 = Math.Clamp((hCell.MudSilt / 3.0f) * 0.6f + (hCell.SuspendedSilt / 7.0f) * 0.4f, 0.0f, 1.0f);
                }
            }

            if (voxelWorld != null)
            {
                int waterHits = 0;
                int iceHits = 0;
                int saltHits = 0;
                float tempAccum = 0.0f;
                int tempSamples = 0;

                for (int k = 0; k < 5; k++)
                {
                    GetCrossSampleOffset(k, out int ox, out int oz);
                    Voxel vIn = voxelWorld.GetVoxel(inVx + ox, inVy, inVz + oz);
                    if (!vIn.IsAir)
                    {
                        tempAccum += vIn.TemperatureK;
                        tempSamples++;
                    }
                    if (vIn.IsFluid && vIn.Material == MaterialId.LiquidWater)
                    {
                        waterHits += Math.Max(1, (int)vIn.FluidDepth1To7);
                        hasVoxelBrine = true;
                    }
                    else if (vIn.Material == MaterialId.SolidIce || vIn.Material == MaterialId.SolidSnow)
                    {
                        iceHits++;
                    }
                    else if (vIn.Material == MaterialId.RockRockSalt)
                    {
                        saltHits++;
                    }
                }

                if (tempSamples > 0)
                {
                    sampledAmbientTempK = Math.Clamp(tempAccum / tempSamples, MinTempK, MaxTempK);
                }

                if (hasVoxelBrine)
                {
                    float voxelDepth01 = Math.Clamp(waterHits / 24.0f, 0.14f, 1.0f);
                    sampledHead01 = linkedHydro ? MathF.Max(sampledHead01, voxelDepth01) : voxelDepth01;
                }

                // Surrounding rock-salt dissolves slightly into the intake brine
                if (saltHits > 0)
                {
                    s.SalinityMassFrac01 = Math.Clamp(
                        s.SalinityMassFrac01 + (saltHits * 0.0025f * FixedDeltaTime),
                        0.0f,
                        MaxSalinityMassFrac01);
                }

                // Nearby glacial ice chills the intake brine
                if (iceHits > 0)
                {
                    sampledAmbientTempK = MathF.Min(sampledAmbientTempK, FreshWaterFreezeTempK - (iceHits * 3.5f));
                }
            }
            else if (!linkedHydro)
            {
                // Standalone headless glacial brine feed replenishment
                sampledHead01 = Math.Clamp(s.HeadWaterDepth01 + (0.04f * FixedDeltaTime), 0.12f, 1.0f);
            }

            s.HasHydrologyLink = linkedHydro ? (byte)1 : (byte)0;
            s.HasVoxelBrineLink = hasVoxelBrine ? (byte)1 : (byte)0;
            s.AmbientVoxelTempK = sampledAmbientTempK;

            // Sample external CausalFluxBus Thermal flux (only external heat sources > 1.5m away to avoid self-feedback)
            float externalThermalFlux = 0.0f;
            if (fluxBus != null)
            {
                float fluxSample = fluxBus.SampleWithDominant(
                    s.Position,
                    CausalFluxKind.Thermal,
                    microTickIndex,
                    out _,
                    out Vector3 dominantPos);
                if (fluxSample > 0.01f && Vector3.DistanceSquared(dominantPos, s.Position) > 2.25f)
                {
                    externalThermalFlux = Math.Clamp(fluxSample, 0.0f, 20.0f);
                }
            }

            // 2. Brine-chilled thermal evolution & colligative freeze-point depression
            s.BrineFreezePointK = ComputeBrineFreezePointK(s.SalinityMassFrac01);

            if (s.BrineFlushCooldownSec > 0.0f)
            {
                s.BrineFlushCooldownSec = MathF.Max(0.0f, s.BrineFlushCooldownSec - FixedDeltaTime);
                // Warm concentrated brine flush raises brine above freezing point
                s.BrineTempK = Math.Clamp(s.BrineTempK + (8.5f * FixedDeltaTime), MinTempK, MaxTempK);
                if (s.BrineFlushCooldownSec <= 0.001f && s.GateDiscipline == GlacialBrineSluiceGateDiscipline.BrineSurgeFlush)
                {
                    s.GateDiscipline = GlacialBrineSluiceGateDiscipline.FullFlume;
                    s.TargetGateOpening01 = 1.0f;
                }
            }
            else
            {
                float targetCoolK = MathF.Min(sampledAmbientTempK, DefaultBrineTempK) + (externalThermalFlux * 2.2f);
                float chillRate = 0.24f * FixedDeltaTime;
                s.BrineTempK = Math.Clamp(s.BrineTempK + ((targetCoolK - s.BrineTempK) * chillRate), MinTempK, MaxTempK);
            }

            s.BrineDensityKgM3 = ComputeBrineDensityKgM3(s.SalinityMassFrac01, s.BrineTempK);
            float freezeMarginK = s.BrineTempK - s.BrineFreezePointK; // <= 0 means brine is at/below freezing point

            // 3. Brine-chilled sluice gate screw-yoke actuation & gate-seal frost resistance
            float frostAccretionGate = freezeMarginK < 3.0f
                ? Math.Clamp((3.0f - freezeMarginK) * 0.014f, 0.002f, 0.08f) * FixedDeltaTime
                : -0.04f * FixedDeltaTime;
            s.GateSealFrost01 = Math.Clamp(s.GateSealFrost01 + frostAccretionGate, 0.0f, 1.0f);
            s.RimeJamResistanceNm = (s.GateSealFrost01 * 280.0f) + (s.WeirRimeThickness01 * 210.0f);

            float gateMobility = Math.Clamp(s.GateScrewTorqueNm / MathF.Max(40.0f, s.GateScrewTorqueNm + s.RimeJamResistanceNm), 0.18f, 1.0f);
            float gateDelta = s.TargetGateOpening01 - s.GateOpening01;
            float maxGateStep = 0.85f * gateMobility * FixedDeltaTime;
            s.GateOpening01 = Math.Clamp(
                s.GateOpening01 + Math.Clamp(gateDelta, -maxGateStep, maxGateStep),
                0.0f,
                1.0f);

            // 4. Rime-ice weir freeze-jamming & hydraulic head backup
            float rimeFreezeRate = 0.0f;
            if (freezeMarginK <= 4.0f)
            {
                float chillIntensity = Math.Clamp((4.0f - freezeMarginK) / 10.0f, 0.05f, 1.6f);
                float splashWetness = 0.25f + (0.75f * s.GateOpening01 * sampledHead01);
                rimeFreezeRate = chillIntensity * splashWetness * 0.038f;
            }
            else
            {
                rimeFreezeRate = -Math.Clamp((freezeMarginK - 4.0f) * 0.018f, 0.01f, 0.25f);
            }

            if (s.BrineFlushCooldownSec > 0.0f)
            {
                rimeFreezeRate -= 0.34f;
            }

            s.WeirRimeThickness01 = Math.Clamp(s.WeirRimeThickness01 + (rimeFreezeRate * FixedDeltaTime), 0.0f, 1.0f);
            s.WeirFreezeJam01 = Math.Clamp((s.WeirRimeThickness01 * 0.92f) + (s.GateSealFrost01 * 0.18f), 0.0f, 0.98f);
            s.EffectiveWeirPass01 = Math.Clamp(1.0f - (s.WeirFreezeJam01 * 0.88f), 0.04f, 1.0f);

            // Head builds up behind a jammed weir when the intake gate is open
            float headBuild = (s.GateOpening01 * 0.25f * s.WeirFreezeJam01) - (s.EffectiveWeirPass01 * 0.08f);
            s.HeadWaterDepth01 = Math.Clamp(sampledHead01 + (headBuild * 0.35f), 0.05f, 1.0f);

            // Open-channel Manning/Torricelli sluice velocity & volumetric flow
            float slopeFactor = MathF.Sqrt(MathF.Max(0.02f, MathF.Sin(s.SluiceSlopeRad)));
            float rawVelocityMps = MathF.Sqrt(2.0f * GravityMps2 * (0.25f + s.HeadWaterDepth01 * 1.4f)) *
                                   (0.65f + 0.95f * slopeFactor);
            float coldViscosityDrag = Math.Clamp(1.0f - ((s.SlurryViscosityPaS - 0.002f) * 18.0f), 0.55f, 1.0f);
            s.JetVelocityMps = rawVelocityMps * s.GateOpening01 * s.EffectiveWeirPass01 * coldViscosityDrag;

            float crossAreaM2 = s.ChannelWidthMeters * (0.14f + (0.42f * s.HeadWaterDepth01)) * s.GateOpening01;
            float baseFlowLps = crossAreaM2 * s.JetVelocityMps * 1000.0f * 0.16f;
            float pressureBoost = 1.0f + Math.Clamp(externalHeadKPa / 180.0f, 0.0f, 0.65f);
            s.SluiceFlowLps = Math.Clamp(baseFlowLps * pressureBoost, 0.0f, 420.0f);

            // Weir crest overflow occurs when jammed weir forces brine over the top rim
            s.WeirOverflowLps = s.WeirFreezeJam01 >= WeirJamThreshold01 && s.GateOpening01 > 0.15f
                ? s.SluiceFlowLps * 0.38f
                : 0.0f;

            // 5. Rime-crust shear breakaway (hydraulic head + dynamic jet shear vs brittle rime yield)
            float hydrostaticHeadKPa = (s.BrineDensityKgM3 * GravityMps2 * (0.35f + s.HeadWaterDepth01 * 1.65f)) * 0.001f;
            float dynamicShearKPa = 0.5f * s.BrineDensityKgM3 * s.JetVelocityMps * s.JetVelocityMps * 0.001f * (1.0f + s.WeirRimeThickness01 * 1.5f);
            s.RimeCrustShearStressKPa = hydrostaticHeadKPa + dynamicShearKPa + (s.GateOpening01 * s.WeirFreezeJam01 * 16.0f);
            s.RimeCrustYieldThresholdKPa = RimeShearBaseYieldKPa + (s.WeirRimeThickness01 * 38.0f) + (freezeMarginK < 0.0f ? 6.0f : 0.0f);

            bool autoShearBreak = s.WeirRimeThickness01 >= 0.42f &&
                                  s.GateOpening01 >= 0.60f &&
                                  s.RimeCrustShearStressKPa >= s.RimeCrustYieldThresholdKPa;

            if (autoShearBreak)
            {
                TriggerRimeShearBreakawayInternal(ref s);
            }

            if (s.ShearBreakawayPulse01 > 0.001f)
            {
                s.ShearBreakawayPulse01 = MathF.Max(0.0f, s.ShearBreakawayPulse01 - (1.45f * FixedDeltaTime));
                s.ShearBreakawayActive = s.ShearBreakawayPulse01 > 0.12f ? (byte)1 : (byte)0;
            }
            else
            {
                s.ShearBreakawayActive = 0;
            }

            // 6. Density-sorted ore-slurry flume transport (Stokes/hindered settling across riffle traps)
            float tempChillBelowRef = MathF.Max(0.0f, FreshWaterFreezeTempK - s.BrineTempK);
            s.SlurryViscosityPaS = 0.0018f + (tempChillBelowRef * 0.00028f) + (s.BedSlurryLoad01 * 0.0025f);
            s.OreDensityKgM3 = GetOreGradeDensityKgM3(s.OreGrade);

            float activeFeedKgPerSec = s.GateOpening01 > 0.05f && s.SluiceFlowLps > 0.4f
                ? s.SlurryFeedRateKgPerSec * Math.Clamp(s.SluiceFlowLps / 18.0f, 0.15f, 1.35f)
                : 0.0f;

            // Density contrast (rho_ore - rho_brine) drives riffle heavy-mineral capture
            float densityContrast = MathF.Max(400.0f, s.OreDensityKgM3 - s.BrineDensityKgM3);
            float optimalVelFactor = Math.Clamp(1.0f - MathF.Abs(s.JetVelocityMps - 2.4f) * 0.16f, 0.35f, 1.0f);
            float viscosityPenalty = Math.Clamp(1.0f - ((s.SlurryViscosityPaS - 0.002f) * 28.0f), 0.35f, 1.0f);
            float weirObstructionPenalty = Math.Clamp(1.0f - (s.WeirFreezeJam01 * 0.55f), 0.15f, 1.0f);

            s.RiffleTrapEfficiency01 = Math.Clamp(
                (densityContrast / 7200.0f) * 0.55f + (optimalVelFactor * 0.35f) + (0.15f * viscosityPenalty),
                0.12f,
                0.96f) * weirObstructionPenalty;

            s.BedSlurryLoad01 = Math.Clamp(
                (activeFeedKgPerSec / 12.0f) + (sampledSilt01 * 0.25f) + (s.WeirFreezeJam01 * 0.22f),
                0.0f,
                1.0f);

            float sortedTotalThisTickKg = activeFeedKgPerSec * FixedDeltaTime;
            float heavyRatio = Math.Clamp(s.RiffleTrapEfficiency01 * (0.28f + 0.12f * (s.OreDensityKgM3 / 7000.0f)), 0.05f, 0.85f);
            float heavyThisTickKg = sortedTotalThisTickKg * heavyRatio;
            float gangueThisTickKg = sortedTotalThisTickKg - heavyThisTickKg;

            s.DenseSiltSortingRatio01 = sortedTotalThisTickKg > 0.0f ? heavyRatio : 0.0f;
            s.HeavyOreRecoveredKg += heavyThisTickKg;
            s.LightGangueTailingKg += gangueThisTickKg;
            s.TotalOreSortedKg += sortedTotalThisTickKg;

            // 7. Sub-zero brine spillway freezing
            s.SpillwayFlowLps = MathF.Max(0.0f, s.SluiceFlowLps - (s.WeirOverflowLps * 0.25f));
            bool spillwaySubZero = s.BrineTempK <= s.BrineFreezePointK + 1.8f || s.AmbientVoxelTempK <= FreshWaterFreezeTempK - 4.0f;

            float spillwayFreezeRate = 0.0f;
            if (spillwaySubZero && s.BrineFlushCooldownSec <= 0.0f)
            {
                // Thin slow-moving spillway films freeze much faster than surging flow
                float stagnationFactor = Math.Clamp(1.15f - (s.SpillwayFlowLps / 42.0f), 0.15f, 1.15f);
                float subZeroDrive = Math.Clamp((s.BrineFreezePointK + 2.0f - MathF.Min(s.BrineTempK, s.AmbientVoxelTempK)) / 10.0f, 0.05f, 1.6f);
                spillwayFreezeRate = stagnationFactor * subZeroDrive * 0.032f;
            }
            else
            {
                spillwayFreezeRate = s.BrineFlushCooldownSec > 0.0f ? -0.32f : -0.04f;
            }

            s.SpillwayFreezeProgress01 = Math.Clamp(spillwayFreezeRate * 12.0f, 0.0f, 1.0f);
            s.SpillwayIceSheet01 = Math.Clamp(s.SpillwayIceSheet01 + (spillwayFreezeRate * FixedDeltaTime), 0.0f, 1.0f);
            s.SpillwayIceMassKg = s.SpillwayIceSheet01 * s.SpillwayLengthMeters * s.ChannelWidthMeters * 110.0f;

            if (s.IsSpillwayFrozen)
            {
                s.SpillwayFlowLps *= 0.22f;
            }

            // 8. Frost-chill thermal sink coupling (VoxelWorld + UnifiedPotentialField + DfPressurizedHydrologyEngine)
            float deltaTempCapacityK = MathF.Max(0.0f, s.AmbientVoxelTempK - s.BrineTempK + 6.0f);
            float activeCirculationFactor = 0.25f + (0.75f * Math.Clamp(s.SluiceFlowLps / 24.0f, 0.0f, 1.0f));
            s.FrostChillSinkWatts = (480.0f + (s.ChannelWidthMeters * s.ChannelLengthMeters * 115.0f)) *
                                    (deltaTempCapacityK / 12.0f) *
                                    activeCirculationFactor;
            float heatStepKj = (s.FrostChillSinkWatts * FixedDeltaTime) * 0.001f;
            s.HeatExtractedKj += heatStepKj;

            float stepBrineLiters = s.SpillwayFlowLps * FixedDeltaTime;
            s.SubTickBrineTransferLiters += stepBrineLiters;

            if (s.SubTickBrineTransferLiters >= 20.0f)
            {
                s.SubTickBrineTransferLiters -= 20.0f;

                if (hydrology != null)
                {
                    int inHx = inVx - hydrologyOffsetX;
                    int inHy = inVy - hydrologyOffsetY;
                    int inHz = inVz - hydrologyOffsetZ;
                    if (hydrology.InBounds(inHx, inHy, inHz))
                    {
                        ref DfPressurizedFluidCell inCell = ref hydrology.GetCell(inHx, inHy, inHz);
                        if (inCell.WaterDepth > 0)
                        {
                            inCell.WaterDepth--;
                            s.CoupledDfCellsCount++;
                        }
                    }

                    int tailHx = lipVx - hydrologyOffsetX;
                    int tailHy = lipVy - hydrologyOffsetY;
                    int tailHz = lipVz - hydrologyOffsetZ;
                    if (hydrology.InBounds(tailHx, tailHy, tailHz))
                    {
                        hydrology.AddWater(tailHx, tailHy, tailHz, 1);
                        s.CoupledDfCellsCount++;
                    }
                }

                if (voxelWorld != null)
                {
                    // Frost-chill voxel thermal sink + spillway ice freeze-over / thaw
                    ushort chillTempK = (ushort)Math.Clamp((int)MathF.Round(s.BrineTempK), 220, 340);
                    Voxel weirVox = voxelWorld.GetVoxel(weirVx, weirVy, weirVz);
                    if (!weirVox.IsAir && !weirVox.IsPlayerBuilt)
                    {
                        voxelWorld.SetVoxel(
                            weirVx, weirVy, weirVz,
                            new Voxel(weirVox.Material, chillTempK, weirVox.Bioluminescence, weirVox.Flags, weirVox.LightLevel, weirVox.FluidVolume, weirVox.Sliders));
                        s.CoupledVoxelsCount++;
                    }

                    Voxel lipVox = voxelWorld.GetVoxel(lipVx, lipVy, lipVz);
                    if (s.IsSpillwayFrozen && lipVox.IsAir && !lipVox.IsArchitectural && !lipVox.IsPlayerBuilt)
                    {
                        voxelWorld.SetVoxel(lipVx, lipVy, lipVz, Voxel.CreateSolid(MaterialId.SolidIce, chillTempK));
                        s.CoupledVoxelsCount++;
                    }
                    else if (!s.IsSpillwayFrozen && lipVox.IsAir && !lipVox.IsArchitectural && !lipVox.IsPlayerBuilt && s.SpillwayFlowLps > 2.0f)
                    {
                        voxelWorld.SetVoxel(lipVx, lipVy, lipVz, Voxel.CreateFluid(MaterialId.LiquidWater, chillTempK, 0, 3));
                        s.CoupledVoxelsCount++;
                    }
                }
            }

            if (unifiedField != null)
            {
                if (heatStepKj > 0.0001f)
                {
                    unifiedField.AddThermalEnthalpy(
                        weirVx,
                        weirVy,
                        weirVz,
                        deltaEnthalpyJ: -(heatStepKj * 1000.0f));
                }

                if (stepBrineLiters > 0.001f)
                {
                    unifiedField.AddFluidMass(
                        lipVx,
                        lipVy,
                        lipVz,
                        deltaWaterKg: stepBrineLiters,
                        deltaSiltKg: gangueThisTickKg,
                        deltaSteamKg: 0.0f);
                }
            }

            // 9. Emit CausalFluxBus pulses & Shear/Freeze events
            if (s.ShearBreakawayActive != 0 || s.IsSpillwayFrozen)
            {
                if (_shearEventCount < MaxShearEvents && (s.ShearBreakawayPulse01 > 0.78f || (microTickIndex % 30UL) == 0UL))
                {
                    _shearEvents[_shearEventCount++] = new GlacialBrineShearEvent
                    {
                        SluiceId = s.SluiceId,
                        WorldPosition = s.WeirCrestPos,
                        ShearedRimeMassKg = s.TotalRimeShearedKg,
                        PeakShearStressKPa = s.RimeCrustShearStressKPa,
                        ReleasedSurgeLps = s.SluiceFlowLps,
                        MicroTickIndex = microTickIndex,
                        IsSpillwayFreezeLock = s.IsSpillwayFrozen ? (byte)1 : (byte)0,
                        IsRimeBreakaway = s.ShearBreakawayActive,
                        Reserved = 0
                    };
                }
            }

            if (fluxBus != null && ((microTickIndex % 6UL) == 0UL || s.ShearBreakawayPulse01 > 0.75f))
            {
                if (s.SpillwayFlowLps > 0.5f)
                {
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        s.SpillwayLipPos,
                        Math.Clamp(s.SpillwayFlowLps * 0.14f, 0.25f, 10.0f),
                        9.0f + s.ChannelWidthMeters,
                        microTickIndex,
                        CausalFluxKind.HydrologyPressure,
                        FluxSourcePillarId));
                }

                if (s.ShearBreakawayPulse01 > 0.55f)
                {
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        s.WeirCrestPos,
                        Math.Clamp(s.RimeCrustShearStressKPa * 0.22f, 0.5f, 12.0f),
                        8.5f,
                        microTickIndex,
                        CausalFluxKind.KineticShockwave,
                        FluxSourcePillarId));
                }
            }

            // 10. Classify operational status
            if (s.GateDiscipline == GlacialBrineSluiceGateDiscipline.SealedShut || s.GateOpening01 <= 0.02f)
            {
                s.Status = GlacialBrineSluiceStatus.Dormant;
            }
            else if (s.ShearBreakawayActive != 0)
            {
                s.Status = GlacialBrineSluiceStatus.RimeShearBreakaway;
                shearBreakawayCount++;
            }
            else if (s.IsSpillwayFrozen)
            {
                s.Status = GlacialBrineSluiceStatus.SpillwayFrozen;
                spillwayFrozenCount++;
            }
            else if (s.IsWeirFrozenJammed)
            {
                s.Status = GlacialBrineSluiceStatus.RimeWeirJamming;
                weirJammedCount++;
            }
            else if (s.FrostChillSinkWatts > 1400.0f && s.SluiceFlowLps < 8.0f)
            {
                s.Status = GlacialBrineSluiceStatus.ThermalSinkActive;
            }
            else
            {
                s.Status = GlacialBrineSluiceStatus.FlowingSorting;
                flowingCount++;
            }

            // 11. Emit spillway cascade plume
            if (_plumeCount < MaxPlumes && (s.SpillwayFlowLps > 0.35f || s.ShearBreakawayActive != 0))
            {
                GetOrientedForward(s.FacingYawRad, out float fwdX, out float fwdZ);
                float flow01 = Math.Clamp(s.SpillwayFlowLps / 45.0f, 0.0f, 1.0f);
                Vector3 impact = s.SpillwayLipPos + new Vector3(fwdX * (0.75f + 1.35f * flow01), -1.15f, fwdZ * (0.75f + 1.35f * flow01));
                _plumes[_plumeCount++] = new GlacialBrineSpillwayPlume
                {
                    SluiceId = s.SluiceId,
                    SpillwayLipPos = s.SpillwayLipPos,
                    PlumeImpactPos = impact,
                    SpillwayFlowLps = s.SpillwayFlowLps,
                    RimeShardBurst01 = s.ShearBreakawayPulse01,
                    SlurryTurbidity01 = Math.Clamp(s.BedSlurryLoad01 * 0.85f, 0.0f, 1.0f),
                    StreamVelocityMps = s.JetVelocityMps,
                    StreamWidthMeters = s.ChannelWidthMeters * 0.72f,
                    OreGrade = s.OreGrade,
                    IsActive = 1,
                    IsShearBreakawayBurst = s.ShearBreakawayActive,
                    Reserved = 0
                };
            }

            sumBrineTempK += s.BrineTempK;
            sumWeirRime01 += s.WeirRimeThickness01;
            sumSpillwayIce01 += s.SpillwayIceSheet01;
            totalFlowLps += s.SluiceFlowLps;
            totalOreKg += s.HeavyOreRecoveredKg;
            totalSinkWatts += s.FrostChillSinkWatts;
            totalHeatKj += s.HeatExtractedKj;
            totalShearedKg += s.TotalRimeShearedKg;
            totalVoxels += s.CoupledVoxelsCount;
            totalDfCells += s.CoupledDfCellsCount;
        }

        _latestFrame = new GlacialBrineSluiceSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveSluiceCount = activeCount,
            FlowingCount = flowingCount,
            WeirJammedCount = weirJammedCount,
            SpillwayFrozenCount = spillwayFrozenCount,
            ShearBreakawayCount = shearBreakawayCount,
            ActivePlumeCount = _plumeCount,
            ShearEventCount = _shearEventCount,
            MeanBrineTempK = activeCount > 0 ? sumBrineTempK / activeCount : DefaultBrineTempK,
            MeanWeirRime01 = activeCount > 0 ? sumWeirRime01 / activeCount : 0.0f,
            MeanSpillwayIce01 = activeCount > 0 ? sumSpillwayIce01 / activeCount : 0.0f,
            TotalSluiceFlowLps = totalFlowLps,
            TotalHeavyOreRecoveredKg = totalOreKg,
            TotalFrostChillSinkWatts = totalSinkWatts,
            TotalHeatExtractedKj = totalHeatKj,
            TotalRimeShearedKg = totalShearedKg,
            CoupledVoxelsStepped = totalVoxels,
            CoupledDfCellsStepped = totalDfCells
        };

        GlacialBrineSluiceSnapshot targetSnapshot = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        targetSnapshot.CopyFrom(
            in _latestFrame,
            _sluices.AsSpan(0, _sluiceCount),
            _plumes.AsSpan(0, _plumeCount));
        _snapshotBuffer.Publish(targetSnapshot);
    }

    public void CaptureSnapshot(GlacialBrineSluiceSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _sluices.AsSpan(0, _sluiceCount),
            _plumes.AsSpan(0, _plumeCount));
    }

    private void TriggerRimeShearBreakawayInternal(ref GlacialBrineSluiceNode s)
    {
        float shedWeir = MathF.Min(s.WeirRimeThickness01, 0.72f);
        float shedSpill = MathF.Min(s.SpillwayIceSheet01, 0.55f);
        float shedMassKg = (shedWeir * 36.0f) + (shedSpill * s.SpillwayIceMassKg * 0.45f) + 2.5f;

        s.WeirRimeThickness01 = MathF.Max(0.04f, s.WeirRimeThickness01 - shedWeir);
        s.GateSealFrost01 = MathF.Max(0.02f, s.GateSealFrost01 * 0.35f);
        s.SpillwayIceSheet01 = MathF.Max(0.04f, s.SpillwayIceSheet01 - shedSpill);
        s.WeirFreezeJam01 = MathF.Max(0.03f, s.WeirRimeThickness01 * 0.85f);
        s.EffectiveWeirPass01 = Math.Clamp(1.0f - (s.WeirFreezeJam01 * 0.85f), 0.15f, 1.0f);

        s.ShearBreakawayPulse01 = 1.0f;
        s.ShearBreakawayActive = 1;
        s.TotalRimeShearedKg += shedMassKg;
        s.BreakawayCount++;

        if (s.GateDiscipline == GlacialBrineSluiceGateDiscipline.RimeBreakerPulse)
        {
            s.GateDiscipline = GlacialBrineSluiceGateDiscipline.FullFlume;
            s.TargetGateOpening01 = 1.0f;
        }
    }

    private int FindSluiceIndex(uint sluiceId)
    {
        for (int i = 0; i < _sluiceCount; i++)
        {
            if (_sluices[i].IsActive != 0 && _sluices[i].SluiceId == sluiceId) return i;
        }
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float DisciplineToDefaultOpening(GlacialBrineSluiceGateDiscipline discipline) => discipline switch
    {
        GlacialBrineSluiceGateDiscipline.SealedShut => 0.0f,
        GlacialBrineSluiceGateDiscipline.ThrottledWeir => 0.38f,
        GlacialBrineSluiceGateDiscipline.FullFlume => 0.88f,
        GlacialBrineSluiceGateDiscipline.BrineSurgeFlush => 1.0f,
        GlacialBrineSluiceGateDiscipline.RimeBreakerPulse => 0.96f,
        _ => 0.75f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeBrineFreezePointK(float salinityMassFrac01)
    {
        float depressed = FreshWaterFreezeTempK - (Math.Clamp(salinityMassFrac01, 0.0f, MaxSalinityMassFrac01) * 82.0f);
        return MathF.Max(EutecticBrineTempK, depressed);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeBrineDensityKgM3(float salinityMassFrac01, float tempK)
    {
        float coldDens = Math.Clamp((FreshWaterFreezeTempK - tempK) * 0.45f, -15.0f, 12.0f);
        return 1000.0f + (Math.Clamp(salinityMassFrac01, 0.0f, MaxSalinityMassFrac01) * 760.0f) + coldDens;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetOreGradeDensityKgM3(GlacialBrineOreGrade grade) => grade switch
    {
        GlacialBrineOreGrade.IronSilt => 5150.0f,
        GlacialBrineOreGrade.CopperTailings => 4350.0f,
        GlacialBrineOreGrade.SilverGalena => 7400.0f,
        GlacialBrineOreGrade.MithrilWash => 6250.0f,
        GlacialBrineOreGrade.GoldPlacer => 19300.0f,
        _ => 5200.0f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetOrientedForward(float yawRad, out float fwdX, out float fwdZ)
    {
        fwdX = MathF.Sin(yawRad);
        fwdZ = MathF.Cos(yawRad);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetCrossSampleOffset(int slot, out int ox, out int oz)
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
