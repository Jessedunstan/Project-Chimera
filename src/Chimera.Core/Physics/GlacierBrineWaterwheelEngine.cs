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
/// Operational hydraulic and mechanical regime of a <see cref="GlacierBrineWaterwheelNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum GlacierBrineWaterwheelStatus : byte
{
    IdleDry = 0,
    Spinning = 1,
    RimeLaden = 2,
    DeIcing = 3,
    SlushChoked = 4,
    FrozenLocked = 5,
    AxleStrained = 6
}

/// <summary>
/// Dwarven glacier brine waterwheel mechanical configuration.
/// </summary>
public enum GlacierBrineWheelType : byte
{
    UndershotSluiceWheel = 0,
    DeepFrostMillWheel = 1
}

/// <summary>
/// Unmanaged dwarven glacier brine waterwheel state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="GlacierBrineWaterwheelEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GlacierBrineWaterwheelNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 FlowDirection;
    public float WheelRadiusMeters;
    public float PaddleWidthMeters;
    public float SluiceLengthMeters;
    public float SluiceSlopeDropMeters;
    public float SalinityMassFrac01;
    public float BrineTempK;
    public float BrineFreezePointK;
    public float BrineDensityKgM3;
    public float SluiceHeadMeters;
    public float SluiceFlowVelocityMps;
    public float SluiceMassFlowKgPerSec;
    public float PaddleImpulseTorqueNm;
    public float RimeIceThickness01;
    public float RimeIceMassKg;
    public float RimeRimDragTorqueNm;
    public float DeIcerScrapeRateKgPerSec;
    public float BronzeAxleTorqueNm;
    public float FrostMillPowerWatts;
    public float FrostMillLoadTorqueNm;
    public float AngularVelocityRadPerSec;
    public float WheelAngleRad;
    public float ShaftRpm;
    public float AxleIntegrity01;
    public float SlushBlockage01;
    public float TotalDeIcedMassKg;
    public float TotalSluiceWaterKg;
    public float TotalMechanicalWorkKj;
    public uint DeIceCycleCount;
    public uint FreezeLockCount;
    public int CoupledVoxelsSampled;
    public int CoupledDfCellsSampled;
    public GlacierBrineWaterwheelStatus Status;
    public GlacierBrineWheelType WheelType;
    public byte IsActive;
    public byte DeIcerScraperEngaged;
    public byte ManualDeIceRequested;
    public byte ManualRepairRequested;
    public byte ManualWarmFlushRequested;
    private byte _reserved0;

    /// <summary>Brine temperature in Celsius.</summary>
    public readonly float BrineTempC => SimulationConstants.KelvinToCelsius(BrineTempK);

    /// <summary>Colligative brine freezing point in Celsius.</summary>
    public readonly float BrineFreezePointC => SimulationConstants.KelvinToCelsius(BrineFreezePointK);

    /// <summary>Thermal margin above the brine freezing point in Kelvin/Celsius.</summary>
    public readonly float SubZeroMarginC => BrineTempK - BrineFreezePointK;

    /// <summary>True when sub-eutectic slush or heavy rim ice has immobilized the bronze wheel.</summary>
    public readonly bool IsFrozenLocked =>
        Status == GlacierBrineWaterwheelStatus.FrozenLocked ||
        (AngularVelocityRadPerSec < 0.02f &&
         (RimeIceThickness01 >= GlacierBrineWaterwheelEngine.FreezeLockRimeThreshold01 ||
          SlushBlockage01 >= GlacierBrineWaterwheelEngine.FreezeLockSlushThreshold01));

    /// <summary>True when bronze axle integrity has fallen below the strain threshold.</summary>
    public readonly bool IsAxleStrained =>
        Status == GlacierBrineWaterwheelStatus.AxleStrained ||
        AxleIntegrity01 < GlacierBrineWaterwheelEngine.AxleStrainThreshold01;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="GlacierBrineWaterwheelEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GlacierBrineWaterwheelSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveWheelCount;
    public int SpinningCount;
    public int RimeLadenCount;
    public int DeIcingCount;
    public int SlushChokedCount;
    public int FrozenLockedCount;
    public int AxleStrainedCount;
    public float TotalFrostMillPowerWatts;
    public float TotalBronzeAxleTorqueNm;
    public float MeanShaftRpm;
    public float MeanBrineTempK;
    public float MinBrineFreezePointK;
    public float MeanRimeIce01;
    public float TotalSluiceFlowKgPerSec;
    public float TotalDeIcedMassKg;
    public float TotalMechanicalWorkKj;
    public uint TotalDeIceCycles;
    public uint TotalFreezeLocks;
    public int CoupledVoxelsStepped;
    public int CoupledDfCellsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class GlacierBrineWaterwheelSnapshot
{
    public GlacierBrineWaterwheelSnapshotFrame Frame;
    public readonly GlacierBrineWaterwheelNode[] Nodes =
        new GlacierBrineWaterwheelNode[GlacierBrineWaterwheelEngine.MaxWheels];
    public int WheelCount;
    public float ScraperEngagedRatio;
    public bool Initialized;

    public void CopyFrom(
        in GlacierBrineWaterwheelSnapshotFrame frame,
        ReadOnlySpan<GlacierBrineWaterwheelNode> sourceNodes,
        float scraperEngagedRatio = 1.0f)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        WheelCount = count;
        ScraperEngagedRatio = scraperEngagedRatio;
        Initialized = true;
    }
}

/// <summary>
/// Pure C# 60 Hz deterministic dwarven glacier brine waterwheel engine.
/// Models colligative sub-zero brine freezing-point depression, undershot paddle impulse torque,
/// rime-ice rim accretion/drag and iron-shod de-icing scraper shedding, cast-bronze axle torque
/// coupling, and frost-mill shaft power coupled to <see cref="VoxelWorld"/>,
/// <see cref="DfPressurizedHydrologyEngine"/>, and <see cref="CausalFluxBus"/>.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class GlacierBrineWaterwheelEngine
{
    public const int MaxWheels = 16;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const byte SourcePillarId = 24;

    public const float GravityMs2 = 9.81f;
    public const float FreshWaterFreezeTempK = 273.15f;
    public const float AmbientGlacialTempK = 266.15f; // -7.0 C glacial cavern
    public const float MinTempK = 235.0f;
    public const float MaxTempK = 360.0f;

    public const float DefaultSalinityMassFrac01 = 0.19f;
    public const float MaxSalinityMassFrac01 = 0.26f;
    public const float DefaultWheelRadiusMeters = 1.85f;
    public const float MinWheelRadiusMeters = 0.85f;
    public const float MaxWheelRadiusMeters = 4.20f;
    public const float DefaultPaddleWidthMeters = 0.95f;
    public const float MinPaddleWidthMeters = 0.40f;
    public const float MaxPaddleWidthMeters = 2.20f;
    public const float DefaultSluiceLengthMeters = 6.50f;
    public const float MinSluiceLengthMeters = 3.00f;
    public const float MaxSluiceLengthMeters = 15.00f;
    public const float DefaultSluiceSlopeDropMeters = 0.85f;
    public const float DefaultFrostMillLoadTorqueNm = 48.0f;
    public const float MaxFrostMillLoadTorqueNm = 1800.0f;

    public const float RimeLadenThreshold01 = 0.32f;
    public const float FreezeLockRimeThreshold01 = 0.88f;
    public const float FreezeLockSlushThreshold01 = 0.84f;
    public const float SlushChokeThreshold01 = 0.52f;
    public const float AxleStrainThreshold01 = 0.40f;

    private const float PaddleImpulseCoeff = 1.48f;
    private const float BronzeDensityAreaKgPerM2 = 42.0f;
    private const float MaxRimeMassKg = 280.0f;

    private readonly GlacierBrineWaterwheelNode[] _nodes = new GlacierBrineWaterwheelNode[MaxWheels];
    private readonly float[] _sluiceTransferAccumKg = new float[MaxWheels];
    private readonly float[] _deIceSlushAccumKg = new float[MaxWheels];
    private readonly float[] _fluxEmitAccum = new float[MaxWheels];

    private readonly GlacierBrineWaterwheelSnapshot[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<GlacierBrineWaterwheelSnapshot> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private int _wheelCount;
    private uint _nextNodeId = 1u;
    private GlacierBrineWaterwheelSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private DfPressurizedHydrologyEngine? _hydrology;
    private int _hydrologyOffsetX;
    private int _hydrologyOffsetY;
    private int _hydrologyOffsetZ;

    public GlacierBrineWaterwheelEngine()
    {
        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].ScraperEngagedRatio = 1.0f;
        _snapshotBuffer = new DoubleBufferedSnapshot<GlacierBrineWaterwheelSnapshot>(_snapshotBuffers[0]);
    }

    public int WheelCount => _wheelCount;
    public ref readonly GlacierBrineWaterwheelSnapshotFrame LatestFrame => ref _latestFrame;
    public DoubleBufferedSnapshot<GlacierBrineWaterwheelSnapshot> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<GlacierBrineWaterwheelNode> Nodes => _nodes.AsSpan(0, _wheelCount);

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
        Array.Clear(_sluiceTransferAccumKg, 0, _sluiceTransferAccumKg.Length);
        Array.Clear(_deIceSlushAccumKg, 0, _deIceSlushAccumKg.Length);
        Array.Clear(_fluxEmitAccum, 0, _fluxEmitAccum.Length);
        _wheelCount = 0;
        _nextNodeId = 1u;
        _latestFrame = default;
        PublishSnapshotInternal(1.0f);
    }

    public uint RegisterWheel(
        Vector3 position,
        Vector3 flowDirection,
        float wheelRadiusMeters = DefaultWheelRadiusMeters,
        float paddleWidthMeters = DefaultPaddleWidthMeters,
        float sluiceLengthMeters = DefaultSluiceLengthMeters,
        float sluiceSlopeDropMeters = DefaultSluiceSlopeDropMeters,
        float salinityMassFrac01 = DefaultSalinityMassFrac01,
        float initialBrineTempK = AmbientGlacialTempK,
        float frostMillLoadTorqueNm = DefaultFrostMillLoadTorqueNm,
        GlacierBrineWheelType wheelType = GlacierBrineWheelType.UndershotSluiceWheel,
        bool deIcerScraperEngaged = true,
        float initialRimeIce01 = 0.14f)
    {
        if (_wheelCount >= MaxWheels)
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

        float safeRadius = float.IsFinite(wheelRadiusMeters)
            ? Math.Clamp(wheelRadiusMeters, MinWheelRadiusMeters, MaxWheelRadiusMeters)
            : DefaultWheelRadiusMeters;
        float safeWidth = float.IsFinite(paddleWidthMeters)
            ? Math.Clamp(paddleWidthMeters, MinPaddleWidthMeters, MaxPaddleWidthMeters)
            : DefaultPaddleWidthMeters;
        float safeLength = float.IsFinite(sluiceLengthMeters)
            ? Math.Clamp(sluiceLengthMeters, MinSluiceLengthMeters, MaxSluiceLengthMeters)
            : DefaultSluiceLengthMeters;
        float safeSlope = float.IsFinite(sluiceSlopeDropMeters)
            ? Math.Clamp(sluiceSlopeDropMeters, 0.10f, 4.50f)
            : DefaultSluiceSlopeDropMeters;
        float safeSalinity = float.IsFinite(salinityMassFrac01)
            ? Math.Clamp(salinityMassFrac01, 0.0f, MaxSalinityMassFrac01)
            : DefaultSalinityMassFrac01;
        float safeTempK = float.IsFinite(initialBrineTempK)
            ? Math.Clamp(initialBrineTempK, MinTempK, MaxTempK)
            : AmbientGlacialTempK;
        float safeLoad = float.IsFinite(frostMillLoadTorqueNm)
            ? Math.Clamp(frostMillLoadTorqueNm, 0.0f, MaxFrostMillLoadTorqueNm)
            : DefaultFrostMillLoadTorqueNm;
        float safeRime = float.IsFinite(initialRimeIce01)
            ? Math.Clamp(initialRimeIce01, 0.0f, 1.0f)
            : 0.14f;

        float freezeK = ComputeBrineFreezePointK(safeSalinity);
        float density = ComputeBrineDensityKgM3(safeSalinity);

        uint id = _nextNodeId++;
        int slot = _wheelCount;
        _nodes[slot] = new GlacierBrineWaterwheelNode
        {
            NodeId = id,
            Position = safePos,
            FlowDirection = safeDir,
            WheelRadiusMeters = safeRadius,
            PaddleWidthMeters = safeWidth,
            SluiceLengthMeters = safeLength,
            SluiceSlopeDropMeters = safeSlope,
            SalinityMassFrac01 = safeSalinity,
            BrineTempK = safeTempK,
            BrineFreezePointK = freezeK,
            BrineDensityKgM3 = density,
            RimeIceThickness01 = safeRime,
            RimeIceMassKg = safeRime * MaxRimeMassKg,
            FrostMillLoadTorqueNm = safeLoad,
            AxleIntegrity01 = 1.0f,
            WheelType = wheelType,
            Status = GlacierBrineWaterwheelStatus.IdleDry,
            IsActive = 1,
            DeIcerScraperEngaged = deIcerScraperEngaged ? (byte)1 : (byte)0
        };

        _sluiceTransferAccumKg[slot] = 0.0f;
        _deIceSlushAccumKg[slot] = 0.0f;
        _fluxEmitAccum[slot] = 0.0f;
        _wheelCount++;
        return id;
    }

    public bool TrySetDeIcerScraper(uint nodeId, bool engaged)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].DeIcerScraperEngaged = engaged ? (byte)1 : (byte)0;
        return true;
    }

    public int SetAllDeIcerScrapers(bool engaged)
    {
        int updated = 0;
        byte val = engaged ? (byte)1 : (byte)0;
        for (int i = 0; i < _wheelCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].DeIcerScraperEngaged = val;
                updated++;
            }
        }
        return updated;
    }

    public bool TryTriggerDeIce(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualDeIceRequested = 1;
        _nodes[idx].DeIcerScraperEngaged = 1;
        return true;
    }

    public int DeIceAllWheels()
    {
        int queued = 0;
        for (int i = 0; i < _wheelCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualDeIceRequested = 1;
                _nodes[i].DeIcerScraperEngaged = 1;
                queued++;
            }
        }
        return queued;
    }

    public bool TrySetSalinity(uint nodeId, float salinityMassFrac01)
    {
        if (!float.IsFinite(salinityMassFrac01))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        float safeSal = Math.Clamp(salinityMassFrac01, 0.0f, MaxSalinityMassFrac01);
        _nodes[idx].SalinityMassFrac01 = safeSal;
        _nodes[idx].BrineFreezePointK = ComputeBrineFreezePointK(safeSal);
        _nodes[idx].BrineDensityKgM3 = ComputeBrineDensityKgM3(safeSal);
        return true;
    }

    public bool TrySetMillLoad(uint nodeId, float loadTorqueNm)
    {
        if (!float.IsFinite(loadTorqueNm))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].FrostMillLoadTorqueNm = Math.Clamp(loadTorqueNm, 0.0f, MaxFrostMillLoadTorqueNm);
        return true;
    }

    public bool TryWarmFlush(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualWarmFlushRequested = 1;
        return true;
    }

    public int WarmFlushAll()
    {
        int queued = 0;
        for (int i = 0; i < _wheelCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualWarmFlushRequested = 1;
                queued++;
            }
        }
        return queued;
    }

    public bool TryRepairAxle(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualRepairRequested = 1;
        return true;
    }

    public int RepairAllAxles()
    {
        int queued = 0;
        for (int i = 0; i < _wheelCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualRepairRequested = 1;
                queued++;
            }
        }
        return queued;
    }

    public bool TryGetNode(uint nodeId, out GlacierBrineWaterwheelNode node)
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
        for (int i = 0; i < _wheelCount; i++)
        {
            if (_nodes[i].NodeId == nodeId)
            {
                return i;
            }
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Analytical Brine Thermodynamics & Wheel Mechanics Helpers
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeBrineFreezePointK(float salinityMassFrac01)
    {
        if (!float.IsFinite(salinityMassFrac01))
        {
            return FreshWaterFreezeTempK;
        }
        float s = Math.Clamp(salinityMassFrac01, 0.0f, MaxSalinityMassFrac01);
        float depressionK = (62.0f * s) + (120.0f * s * s);
        return Math.Clamp(FreshWaterFreezeTempK - depressionK, 248.0f, FreshWaterFreezeTempK);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeBrineDensityKgM3(float salinityMassFrac01)
    {
        if (!float.IsFinite(salinityMassFrac01))
        {
            return 1000.0f;
        }
        float s = Math.Clamp(salinityMassFrac01, 0.0f, MaxSalinityMassFrac01);
        return 1000.0f * (1.0f + (0.76f * s));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeBrineViscosityFactor(float brineTempK, float freezePointK)
    {
        float safeTemp = float.IsFinite(brineTempK) ? Math.Clamp(brineTempK, MinTempK, MaxTempK) : AmbientGlacialTempK;
        float safeFreeze = float.IsFinite(freezePointK) ? Math.Clamp(freezePointK, 248.0f, FreshWaterFreezeTempK) : FreshWaterFreezeTempK;
        float marginK = MathF.Max(0.0f, safeTemp - safeFreeze);
        // Hyper-saline chilled brine thickens near its eutectic slush point
        return Math.Clamp(1.0f + (1.85f * MathF.Exp(-marginK * 0.22f)), 1.0f, 3.2f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeWheelMomentOfInertiaKgM2(float wheelRadiusMeters, float paddleWidthMeters, float rimeMassKg)
    {
        float r = Math.Clamp(wheelRadiusMeters, MinWheelRadiusMeters, MaxWheelRadiusMeters);
        float w = Math.Clamp(paddleWidthMeters, MinPaddleWidthMeters, MaxPaddleWidthMeters);
        float rimMass = BronzeDensityAreaKgPerM2 * (2.0f * MathF.PI * r * (0.28f + 0.35f * w));
        float safeRime = float.IsFinite(rimeMassKg) ? Math.Clamp(rimeMassKg, 0.0f, MaxRimeMassKg) : 0.0f;
        return MathF.Max(15.0f, (rimMass * 0.72f + safeRime) * r * r);
    }

    // ------------------------------------------------------------------------
    // 60 Hz Simulation Step
    // ------------------------------------------------------------------------

    public GlacierBrineWaterwheelSnapshotFrame Step(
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
        int spinningCount = 0;
        int rimeLadenCount = 0;
        int deIcingCount = 0;
        int slushChokedCount = 0;
        int frozenLockedCount = 0;
        int axleStrainedCount = 0;

        float totalPowerWatts = 0.0f;
        float totalTorqueNm = 0.0f;
        float sumRpm = 0.0f;
        float sumBrineTempK = 0.0f;
        float minFreezePointK = float.MaxValue;
        float sumRime01 = 0.0f;
        float totalSluiceFlow = 0.0f;
        float totalDeIcedKg = 0.0f;
        float totalWorkKj = 0.0f;
        uint totalDeIceCycles = 0u;
        uint totalFreezeLocks = 0u;
        int coupledVoxels = 0;
        int coupledDfCells = 0;
        int scraperEngagedCount = 0;

        Span<GlacierBrineWaterwheelNode> nodes = _nodes.AsSpan(0, _wheelCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref GlacierBrineWaterwheelNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }
            activeCount++;
            if (node.DeIcerScraperEngaged != 0)
            {
                scraperEngagedCount++;
            }

            if (node.ManualRepairRequested != 0)
            {
                node.ManualRepairRequested = 0;
                node.AxleIntegrity01 = 1.0f;
            }

            // 1. Sample Glacial Sluice Intake, Paddle Trough & Outfall from VoxelWorld & DfPressurizedHydrologyEngine
            SampleGlacialSluiceStations(
                in node,
                voxelWorld,
                hydrology,
                hydrologyOffsetX,
                hydrologyOffsetY,
                hydrologyOffsetZ,
                out float sluiceHeadM,
                out float inflowVelMps,
                out float sampledTempK,
                out float saltExposure01,
                out float iceLoad01,
                out bool sluiceBlockedSolid,
                out int voxelsSampled,
                out int dfCellsSampled);

            // Apply CausalFluxBus external hydrology pressure, thermal warming, and shockwaves
            float externalShock = 0.0f;
            if (fluxBus != null)
            {
                Vector3 paddlePos = ComputePaddlePosition(in node);
                float hydroFlux = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (float.IsFinite(hydroFlux) && hydroFlux > 0.0f)
                {
                    sluiceHeadM = Math.Clamp(sluiceHeadM + MathF.Min(1.8f, hydroFlux * 0.16f), 0.0f, 12.0f);
                }

                float thermalFlux = fluxBus.Sample(paddlePos, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    sampledTempK = Math.Clamp(sampledTempK + MathF.Min(65.0f, thermalFlux * 6.5f), MinTempK, MaxTempK);
                }

                float shockFlux = fluxBus.Sample(paddlePos, CausalFluxKind.KineticShockwave, microTickIndex);
                float seismicFlux = fluxBus.Sample(paddlePos, CausalFluxKind.SeismicStrain, microTickIndex);
                externalShock = (float.IsFinite(shockFlux) ? shockFlux : 0.0f) +
                                (float.IsFinite(seismicFlux) ? seismicFlux : 0.0f);
                if (externalShock > 3.8f)
                {
                    float damage = Math.Clamp((externalShock - 3.8f) * 0.014f * FixedDeltaTime, 0.0f, 0.20f);
                    node.AxleIntegrity01 = MathF.Max(0.0f, node.AxleIntegrity01 - damage);
                }
            }

            if (node.ManualWarmFlushRequested != 0)
            {
                sampledTempK = MathF.Max(sampledTempK, FreshWaterFreezeTempK + 4.5f);
                node.SlushBlockage01 = MathF.Max(0.0f, node.SlushBlockage01 - (0.55f * FixedDeltaTime));
                node.RimeIceThickness01 = MathF.Max(0.0f, node.RimeIceThickness01 - (0.35f * FixedDeltaTime));
                if (node.SlushBlockage01 <= 0.02f && node.RimeIceThickness01 <= 0.05f)
                {
                    node.ManualWarmFlushRequested = 0;
                }
            }

            // Brine salinity enrichment when flowing past halite/rock-salt seams
            if (saltExposure01 > 0.05f && sluiceHeadM > 0.05f)
            {
                float targetSal = Math.Clamp(node.SalinityMassFrac01 + (saltExposure01 * 0.04f), 0.0f, 0.233f);
                node.SalinityMassFrac01 += (targetSal - node.SalinityMassFrac01) * Math.Clamp(0.25f * FixedDeltaTime, 0.0f, 1.0f);
            }

            // Thermal relaxation toward sampled glacial brine temperature
            node.BrineTempK += (sampledTempK - node.BrineTempK) * Math.Clamp(0.85f * FixedDeltaTime, 0.0f, 1.0f);
            node.BrineTempK = Math.Clamp(node.BrineTempK, MinTempK, MaxTempK);
            node.BrineFreezePointK = ComputeBrineFreezePointK(node.SalinityMassFrac01);
            node.BrineDensityKgM3 = ComputeBrineDensityKgM3(node.SalinityMassFrac01);

            node.SluiceHeadMeters = sluiceHeadM;
            node.CoupledVoxelsSampled = voxelsSampled;
            node.CoupledDfCellsSampled = dfCellsSampled;
            coupledVoxels += voxelsSampled;
            coupledDfCells += dfCellsSampled;

            // 2. Sub-Zero Brine Slush Formation / Melting around Colligative Freezing Point
            float thermalMarginK = node.BrineTempK - node.BrineFreezePointK;
            if (sluiceHeadM > 0.05f && thermalMarginK < 0.0f)
            {
                float freezeRate = Math.Clamp((-thermalMarginK) * 0.045f, 0.01f, 0.35f) * (1.0f + iceLoad01);
                node.SlushBlockage01 = Math.Clamp(node.SlushBlockage01 + (freezeRate * FixedDeltaTime), 0.0f, 1.0f);
            }
            else if (thermalMarginK > 0.5f)
            {
                float meltRate = Math.Clamp(thermalMarginK * 0.035f, 0.01f, 0.45f) + (sluiceHeadM > 0.25f ? 0.02f : 0.0f);
                node.SlushBlockage01 = MathF.Max(0.0f, node.SlushBlockage01 - (meltRate * FixedDeltaTime));
            }

            // 3. Glacial Sluice Flow & Undershot Brine Paddle Impulse
            bool hasSluiceFlow = !sluiceBlockedSolid && (sluiceHeadM >= 0.08f || inflowVelMps >= 0.15f);
            float effectiveHeadM = hasSluiceFlow
                ? sluiceHeadM * (1.0f - (0.82f * node.SlushBlockage01))
                : 0.0f;

            float viscosityFactor = ComputeBrineViscosityFactor(node.BrineTempK, node.BrineFreezePointK);
            float targetSluiceVel = hasSluiceFlow
                ? (MathF.Sqrt((2.0f * GravityMs2 * (effectiveHeadM + (node.SluiceSlopeDropMeters * 0.55f))) +
                              (inflowVelMps * inflowVelMps)) / MathF.Sqrt(viscosityFactor)) *
                  (1.0f - (0.72f * node.SlushBlockage01))
                : 0.0f;

            node.SluiceFlowVelocityMps += (targetSluiceVel - node.SluiceFlowVelocityMps) *
                                          Math.Clamp(4.5f * FixedDeltaTime, 0.0f, 1.0f);
            if (!hasSluiceFlow && node.SluiceFlowVelocityMps < 0.02f)
            {
                node.SluiceFlowVelocityMps = 0.0f;
            }

            float sluiceCrossAreaM2 = node.PaddleWidthMeters * Math.Clamp(effectiveHeadM, 0.0f, node.WheelRadiusMeters * 0.58f);
            float sluiceMassFlow = Math.Clamp(sluiceCrossAreaM2 * node.SluiceFlowVelocityMps * node.BrineDensityKgM3, 0.0f, 2400.0f);
            node.SluiceMassFlowKgPerSec = sluiceMassFlow;
            node.TotalSluiceWaterKg += sluiceMassFlow * FixedDeltaTime;

            float pitchRadiusM = node.WheelRadiusMeters * 0.86f;
            float rimTangentialSpeed = node.AngularVelocityRadPerSec * pitchRadiusM;
            float relVelMps = node.SluiceFlowVelocityMps - rimTangentialSpeed;
            float paddleBiteEfficiency = (1.0f - (0.36f * node.RimeIceThickness01)) *
                                         (node.WheelType == GlacierBrineWheelType.DeepFrostMillWheel ? 1.14f : 1.0f);
            float paddleTorqueNm = hasSluiceFlow
                ? 0.5f * node.BrineDensityKgM3 * sluiceCrossAreaM2 * PaddleImpulseCoeff *
                  pitchRadiusM * relVelMps * MathF.Abs(relVelMps) * paddleBiteEfficiency
                : 0.0f;
            paddleTorqueNm = Math.Clamp(paddleTorqueNm, -6500.0f, 9500.0f);
            node.PaddleImpulseTorqueNm = paddleTorqueNm;

            // 4. Rime-Ice Rim Accretion, Hydrodynamic Rim Drag & Iron-Shod De-Icing Scrape
            bool coldSprayEnv = node.BrineTempK < FreshWaterFreezeTempK;
            if (coldSprayEnv && (hasSluiceFlow || MathF.Abs(node.AngularVelocityRadPerSec) > 0.05f))
            {
                float subZeroDrive = Math.Clamp((FreshWaterFreezeTempK - node.BrineTempK) / 14.0f, 0.10f, 1.8f);
                float splashDrive = hasSluiceFlow ? (0.45f + 0.55f * MathF.Min(1.0f, node.SluiceFlowVelocityMps * 0.35f)) : 0.18f;
                float rimeAccretion = 0.011f * subZeroDrive * splashDrive * (1.0f + iceLoad01);
                node.RimeIceThickness01 = Math.Clamp(node.RimeIceThickness01 + (rimeAccretion * FixedDeltaTime), 0.0f, 1.0f);
            }
            else if (node.BrineTempK > FreshWaterFreezeTempK + 1.5f)
            {
                float thawRate = Math.Clamp((node.BrineTempK - FreshWaterFreezeTempK) * 0.018f, 0.005f, 0.25f);
                node.RimeIceThickness01 = MathF.Max(0.0f, node.RimeIceThickness01 - (thawRate * FixedDeltaTime));
            }

            float scrapeRateKgPerSec = 0.0f;
            float scraperDragTorqueNm = 0.0f;
            bool scraperEngaged = node.DeIcerScraperEngaged != 0;
            bool manualDeIce = node.ManualDeIceRequested != 0;

            if ((scraperEngaged && node.RimeIceThickness01 > 0.02f && MathF.Abs(node.AngularVelocityRadPerSec) > 0.08f) ||
                manualDeIce)
            {
                float prevRime = node.RimeIceThickness01;
                float tangentialDrive = MathF.Min(2.4f, MathF.Abs(node.AngularVelocityRadPerSec) * node.WheelRadiusMeters * 0.45f);
                float scrapeThickRate = manualDeIce
                    ? 0.48f + (0.18f * tangentialDrive)
                    : 0.024f + (0.042f * tangentialDrive);

                float removedFrac = MathF.Min(node.RimeIceThickness01, scrapeThickRate * FixedDeltaTime);
                node.RimeIceThickness01 = MathF.Max(0.0f, node.RimeIceThickness01 - removedFrac);
                float removedMassKg = removedFrac * MaxRimeMassKg;
                scrapeRateKgPerSec = removedMassKg / FixedDeltaTime;
                node.TotalDeIcedMassKg += removedMassKg;
                _deIceSlushAccumKg[i] += removedMassKg;

                if (prevRime >= RimeLadenThreshold01 && node.RimeIceThickness01 < RimeLadenThreshold01)
                {
                    node.DeIceCycleCount++;
                }

                if (manualDeIce && node.RimeIceThickness01 <= 0.03f)
                {
                    node.ManualDeIceRequested = 0;
                }

                // Scraper blade shear friction on rim
                float speedSign = MathF.Abs(node.AngularVelocityRadPerSec) > 0.01f
                    ? MathF.Sign(node.AngularVelocityRadPerSec)
                    : 0.0f;
                scraperDragTorqueNm = speedSign * (4.0f + (26.0f * prevRime)) * node.WheelRadiusMeters;
            }
            node.DeIcerScrapeRateKgPerSec = scrapeRateKgPerSec;
            node.RimeIceMassKg = node.RimeIceThickness01 * MaxRimeMassKg;

            // Rime-ice drag torque grows nonlinearly with encrusted rim thickness and speed
            float rimeDragTorqueNm = (1.2f + (28.0f * node.RimeIceThickness01 * node.RimeIceThickness01)) *
                                     node.WheelRadiusMeters * node.AngularVelocityRadPerSec * viscosityFactor;
            node.RimeRimDragTorqueNm = rimeDragTorqueNm;

            // 5. Bronze Axle Torque Coupling, Bearing Friction & Frost-Mill Shaft Power
            bool freezeLocked = !manualDeIce &&
                                (node.RimeIceThickness01 >= FreezeLockRimeThreshold01 ||
                                 node.SlushBlockage01 >= FreezeLockSlushThreshold01 ||
                                 thermalMarginK < -2.2f);

            float bearingColdFactor = node.BrineTempK < 258.15f ? 1.65f : 1.0f;
            float bearingFrictionNm = MathF.Abs(node.AngularVelocityRadPerSec) > 0.005f
                ? MathF.Sign(node.AngularVelocityRadPerSec) * (5.5f + 1.8f * MathF.Abs(node.AngularVelocityRadPerSec)) * bearingColdFactor
                : 0.0f;

            float speedRamp01 = Math.Clamp(MathF.Abs(node.AngularVelocityRadPerSec) / 0.35f, 0.0f, 1.0f);
            float activeMillLoadNm = MathF.Abs(node.AngularVelocityRadPerSec) > 0.005f
                ? MathF.Sign(node.AngularVelocityRadPerSec) * node.FrostMillLoadTorqueNm * speedRamp01
                : 0.0f;

            float axleHealthFactor = Math.Clamp(0.25f + (0.75f * node.AxleIntegrity01), 0.25f, 1.0f);

            if (freezeLocked)
            {
                bool wasSpinning = node.AngularVelocityRadPerSec >= 0.05f;
                node.AngularVelocityRadPerSec *= MathF.Max(0.0f, 1.0f - (9.0f * FixedDeltaTime));
                if (node.AngularVelocityRadPerSec < 0.01f)
                {
                    node.AngularVelocityRadPerSec = 0.0f;
                }
                if (wasSpinning && node.AngularVelocityRadPerSec == 0.0f)
                {
                    node.FreezeLockCount++;
                }

                // Sluice thrust against a frozen-locked wheel strains the bronze axle
                if (MathF.Abs(paddleTorqueNm) > 180.0f)
                {
                    float stallWear = Math.Clamp((MathF.Abs(paddleTorqueNm) - 180.0f) * 0.000018f * FixedDeltaTime, 0.0f, 0.05f);
                    node.AxleIntegrity01 = MathF.Max(0.0f, node.AxleIntegrity01 - stallWear);
                }

                node.BronzeAxleTorqueNm = 0.0f;
                node.FrostMillPowerWatts = 0.0f;
            }
            else
            {
                float netTorqueNm = paddleTorqueNm - rimeDragTorqueNm - scraperDragTorqueNm - bearingFrictionNm - activeMillLoadNm;
                float inertiaKgM2 = ComputeWheelMomentOfInertiaKgM2(
                    node.WheelRadiusMeters,
                    node.PaddleWidthMeters,
                    node.RimeIceMassKg);

                float alpha = (netTorqueNm / inertiaKgM2) * axleHealthFactor;
                node.AngularVelocityRadPerSec = Math.Clamp(
                    node.AngularVelocityRadPerSec + (alpha * FixedDeltaTime),
                    -2.0f,
                    14.0f);

                if (!hasSluiceFlow && MathF.Abs(node.AngularVelocityRadPerSec) < 0.025f)
                {
                    node.AngularVelocityRadPerSec = 0.0f;
                }

                // Net torque transmitted through bronze axle to the frost-mill crown
                float deliveredTorqueNm = MathF.Max(0.0f, (paddleTorqueNm - rimeDragTorqueNm - scraperDragTorqueNm - bearingFrictionNm) * axleHealthFactor);
                node.BronzeAxleTorqueNm = deliveredTorqueNm;
                float shaftPowerW = MathF.Max(0.0f, deliveredTorqueNm * MathF.Max(0.0f, node.AngularVelocityRadPerSec));
                node.FrostMillPowerWatts = shaftPowerW;
                node.TotalMechanicalWorkKj += (shaftPowerW * 0.001f) * FixedDeltaTime;

                if (deliveredTorqueNm > 4200.0f)
                {
                    float overTorqueWear = Math.Clamp((deliveredTorqueNm - 4200.0f) * 0.000012f * FixedDeltaTime, 0.0f, 0.04f);
                    node.AxleIntegrity01 = MathF.Max(0.0f, node.AxleIntegrity01 - overTorqueWear);
                }
            }

            node.WheelAngleRad = (node.WheelAngleRad + (node.AngularVelocityRadPerSec * FixedDeltaTime)) % MathF.Tau;
            if (node.WheelAngleRad < 0.0f)
            {
                node.WheelAngleRad += MathF.Tau;
            }
            node.ShaftRpm = (node.AngularVelocityRadPerSec * 60.0f) / MathF.Tau;

            // 6. Couple Subterranean Sluice Outflow & Scraped Slush to VoxelWorld, Hydrology & CausalFluxBus
            _sluiceTransferAccumKg[i] += sluiceMassFlow * FixedDeltaTime;
            if (voxelWorld != null && (microTickIndex % 4UL) == 0UL)
            {
                CoupleWheelToVoxelWorld(
                    in node,
                    voxelWorld,
                    ref _sluiceTransferAccumKg[i],
                    ref _deIceSlushAccumKg[i]);
            }

            if (hydrology != null)
            {
                CoupleWheelToHydrology(
                    in node,
                    hydrology,
                    hydrologyOffsetX,
                    hydrologyOffsetY,
                    hydrologyOffsetZ);
            }

            if (fluxBus != null)
            {
                EmitWheelCausalFlux(in node, fluxBus, microTickIndex, ref _fluxEmitAccum[i]);
            }

            // 7. Operational Status Classification
            if (node.AxleIntegrity01 < AxleStrainThreshold01)
            {
                node.Status = GlacierBrineWaterwheelStatus.AxleStrained;
                axleStrainedCount++;
            }
            else if (freezeLocked)
            {
                node.Status = GlacierBrineWaterwheelStatus.FrozenLocked;
                frozenLockedCount++;
            }
            else if (node.SlushBlockage01 >= SlushChokeThreshold01)
            {
                node.Status = GlacierBrineWaterwheelStatus.SlushChoked;
                slushChokedCount++;
            }
            else if (scrapeRateKgPerSec > 0.25f)
            {
                node.Status = GlacierBrineWaterwheelStatus.DeIcing;
                deIcingCount++;
            }
            else if (node.RimeIceThickness01 >= RimeLadenThreshold01)
            {
                node.Status = GlacierBrineWaterwheelStatus.RimeLaden;
                rimeLadenCount++;
            }
            else if (node.AngularVelocityRadPerSec >= 0.08f && sluiceMassFlow > 0.25f)
            {
                node.Status = GlacierBrineWaterwheelStatus.Spinning;
                spinningCount++;
            }
            else
            {
                node.Status = GlacierBrineWaterwheelStatus.IdleDry;
            }

            totalPowerWatts += node.FrostMillPowerWatts;
            totalTorqueNm += node.BronzeAxleTorqueNm;
            sumRpm += node.ShaftRpm;
            sumBrineTempK += node.BrineTempK;
            if (node.BrineFreezePointK < minFreezePointK)
            {
                minFreezePointK = node.BrineFreezePointK;
            }
            sumRime01 += node.RimeIceThickness01;
            totalSluiceFlow += node.SluiceMassFlowKgPerSec;
            totalDeIcedKg += node.TotalDeIcedMassKg;
            totalWorkKj += node.TotalMechanicalWorkKj;
            totalDeIceCycles += node.DeIceCycleCount;
            totalFreezeLocks += node.FreezeLockCount;
        }

        float scraperRatio = activeCount > 0 ? scraperEngagedCount / (float)activeCount : 1.0f;
        _latestFrame = new GlacierBrineWaterwheelSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveWheelCount = activeCount,
            SpinningCount = spinningCount,
            RimeLadenCount = rimeLadenCount,
            DeIcingCount = deIcingCount,
            SlushChokedCount = slushChokedCount,
            FrozenLockedCount = frozenLockedCount,
            AxleStrainedCount = axleStrainedCount,
            TotalFrostMillPowerWatts = totalPowerWatts,
            TotalBronzeAxleTorqueNm = totalTorqueNm,
            MeanShaftRpm = activeCount > 0 ? sumRpm / activeCount : 0.0f,
            MeanBrineTempK = activeCount > 0 ? sumBrineTempK / activeCount : AmbientGlacialTempK,
            MinBrineFreezePointK = activeCount > 0 ? minFreezePointK : FreshWaterFreezeTempK,
            MeanRimeIce01 = activeCount > 0 ? sumRime01 / activeCount : 0.0f,
            TotalSluiceFlowKgPerSec = totalSluiceFlow,
            TotalDeIcedMassKg = totalDeIcedKg,
            TotalMechanicalWorkKj = totalWorkKj,
            TotalDeIceCycles = totalDeIceCycles,
            TotalFreezeLocks = totalFreezeLocks,
            CoupledVoxelsStepped = coupledVoxels,
            CoupledDfCellsStepped = coupledDfCells
        };

        PublishSnapshotInternal(scraperRatio);
        return _latestFrame;
    }

    public void CaptureSnapshot(GlacierBrineWaterwheelSnapshot targetBuffer)
    {
        float ratio = ComputeScraperEngagedRatio();
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _wheelCount), ratio);
    }

    private float ComputeScraperEngagedRatio()
    {
        int active = 0;
        int engaged = 0;
        for (int i = 0; i < _wheelCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                active++;
                if (_nodes[i].DeIcerScraperEngaged != 0)
                {
                    engaged++;
                }
            }
        }
        return active > 0 ? engaged / (float)active : 1.0f;
    }

    private void PublishSnapshotInternal(float scraperRatio = 1.0f)
    {
        _snapshotBufferIdx ^= 1;
        GlacierBrineWaterwheelSnapshot next = _snapshotBuffers[_snapshotBufferIdx];
        next.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _wheelCount), scraperRatio);
        _snapshotBuffer.Publish(next);
    }

    // ------------------------------------------------------------------------
    // Spatial Coupling (VoxelWorld, DfPressurizedHydrologyEngine, CausalFluxBus)
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputePaddlePosition(in GlacierBrineWaterwheelNode node) =>
        node.Position + (node.FlowDirection * (node.SluiceLengthMeters * 0.45f)) -
        new Vector3(0.0f, node.SluiceSlopeDropMeters * 0.45f, 0.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeSluiceOutfallPosition(in GlacierBrineWaterwheelNode node) =>
        node.Position + (node.FlowDirection * node.SluiceLengthMeters) -
        new Vector3(0.0f, node.SluiceSlopeDropMeters, 0.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeFrostMillPosition(in GlacierBrineWaterwheelNode node)
    {
        Vector3 lateral = Vector3.Cross(Vector3.UnitY, node.FlowDirection);
        if (lateral.LengthSquared() < 1e-6f)
        {
            lateral = Vector3.UnitZ;
        }
        else
        {
            lateral = Vector3.Normalize(lateral);
        }
        return ComputePaddlePosition(in node) +
               new Vector3(0.0f, node.WheelRadiusMeters, 0.0f) +
               (lateral * ((node.PaddleWidthMeters * 0.5f) + 1.15f));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsWaterMaterial(MaterialId mat)
    {
        return mat == MaterialId.LiquidWater;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFrozenGlacialMaterial(MaterialId mat)
    {
        return mat == MaterialId.SolidIce || mat == MaterialId.SolidSnow;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsSaltMaterial(MaterialId mat)
    {
        return mat == MaterialId.RockRockSalt;
    }

    private static void SampleGlacialSluiceStations(
        in GlacierBrineWaterwheelNode node,
        VoxelWorld? voxelWorld,
        DfPressurizedHydrologyEngine? hydrology,
        int offsetX,
        int offsetY,
        int offsetZ,
        out float sluiceHeadM,
        out float inflowVelMps,
        out float sampledTempK,
        out float saltExposure01,
        out float iceLoad01,
        out bool sluiceBlockedSolid,
        out int voxelsSampled,
        out int dfCellsSampled)
    {
        sluiceHeadM = 0.0f;
        inflowVelMps = 0.0f;
        sampledTempK = AmbientGlacialTempK;
        saltExposure01 = 0.0f;
        iceLoad01 = 0.0f;
        sluiceBlockedSolid = false;
        voxelsSampled = 0;
        dfCellsSampled = 0;

        Vector3 paddlePos = ComputePaddlePosition(in node);
        int ix = (int)MathF.Floor(node.Position.X);
        int iy = (int)MathF.Floor(node.Position.Y);
        int iz = (int)MathF.Floor(node.Position.Z);

        int px = (int)MathF.Floor(paddlePos.X);
        int py = (int)MathF.Floor(paddlePos.Y);
        int pz = (int)MathF.Floor(paddlePos.Z);

        if (voxelWorld != null)
        {
            float maxColWaterM = 0.0f;
            float tempSum = 0.0f;
            int tempCount = 0;
            int saltHits = 0;
            int iceHits = 0;

            Voxel paddleCenterVox = voxelWorld.GetVoxel(px, py, pz);
            voxelsSampled++;
            if (paddleCenterVox.IsSolid && !IsFrozenGlacialMaterial(paddleCenterVox.Material))
            {
                sluiceBlockedSolid = true;
            }

            // Sample 3x3x3 intake glacial brine well
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    float colWater = 0.0f;
                    for (int dy = -1; dy <= 2; dy++)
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
                            colWater += Math.Clamp(v.FluidSlider, 0.05f, 1.0f);
                        }
                        else if (IsFrozenGlacialMaterial(v.Material))
                        {
                            iceHits++;
                        }
                        else if (IsSaltMaterial(v.Material))
                        {
                            saltHits++;
                        }
                    }
                    if (colWater > maxColWaterM)
                    {
                        maxColWaterM = colWater;
                    }
                }
            }

            sluiceHeadM = maxColWaterM;
            if (tempCount > 0)
            {
                sampledTempK = Math.Clamp(tempSum / tempCount, MinTempK, MaxTempK);
            }
            saltExposure01 = Math.Clamp(saltHits / 6.0f, 0.0f, 1.0f);
            iceLoad01 = Math.Clamp(iceHits / 10.0f, 0.0f, 1.0f);
        }

        if (hydrology != null)
        {
            float kPaToM = 1000.0f / (MathF.Max(1.0f, hydrology.FluidDensityKgM3) * MathF.Max(0.1f, hydrology.GravityMs2));
            int hix = ix - offsetX;
            int hiy = iy - offsetY;
            int hiz = iz - offsetZ;

            for (int dy = 0; dy <= 1; dy++)
            {
                if (hydrology.TryGetCellSample(hix, hiy + dy, hiz, out DfPressurizedFluidCell hCell))
                {
                    dfCellsSampled++;
                    if (!hCell.IsSolid && hCell.HasFluid)
                    {
                        float cellDepthM = hCell.WaterDepth / 7.0f;
                        float headM = MathF.Max(cellDepthM, hCell.PressureHeadKPa * kPaToM);
                        sluiceHeadM = MathF.Max(sluiceHeadM, headM + dy);

                        float alongVel = (hCell.FlowVelocityX * node.FlowDirection.X) +
                                         (hCell.FlowVelocityZ * node.FlowDirection.Z);
                        float speedMag = hCell.VelocityMagnitude;
                        inflowVelMps = MathF.Max(inflowVelMps, MathF.Max(alongVel, speedMag * 0.65f));
                    }
                }
            }

            int hpx = px - offsetX;
            int hpy = py - offsetY;
            int hpz = pz - offsetZ;
            if (hydrology.TryGetCellSample(hpx, hpy, hpz, out DfPressurizedFluidCell pCell))
            {
                dfCellsSampled++;
                if (pCell.IsSolid)
                {
                    sluiceBlockedSolid = true;
                }
                else if (pCell.HasFluid)
                {
                    sluiceHeadM = MathF.Max(sluiceHeadM, pCell.WaterDepth / 7.0f);
                    inflowVelMps = MathF.Max(inflowVelMps, pCell.VelocityMagnitude * 0.75f);
                }
            }
        }
    }

    private static void CoupleWheelToVoxelWorld(
        in GlacierBrineWaterwheelNode node,
        VoxelWorld voxelWorld,
        ref float sluiceTransferAccumKg,
        ref float deIceSlushAccumKg)
    {
        if (sluiceTransferAccumKg < 30.0f && deIceSlushAccumKg < 4.0f)
        {
            return;
        }

        Vector3 outfall = ComputeSluiceOutfallPosition(in node);
        int ox = (int)MathF.Floor(outfall.X);
        int oy = (int)MathF.Floor(outfall.Y);
        int oz = (int)MathF.Floor(outfall.Z);
        ushort brineTempK = (ushort)Math.Clamp((int)MathF.Round(node.BrineTempK), 245, 360);

        if (sluiceTransferAccumKg >= 30.0f)
        {
            int ix = (int)MathF.Floor(node.Position.X);
            int iy = (int)MathF.Floor(node.Position.Y);
            int iz = (int)MathF.Floor(node.Position.Z);

            Voxel intakeVox = voxelWorld.GetVoxel(ix, iy, iz);
            byte transferVol = (byte)Math.Clamp((int)(sluiceTransferAccumKg * 0.10f), 8, 56);
            if (IsWaterMaterial(intakeVox.Material) && intakeVox.FluidVolume > 40)
            {
                byte nextVol = (byte)Math.Max(20, intakeVox.FluidVolume - (transferVol / 3));
                voxelWorld.SetVoxel(ix, iy, iz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    intakeVox.TemperatureK,
                    intakeVox.Bioluminescence,
                    fluidVolume: nextVol));
            }

            Voxel outVox = voxelWorld.GetVoxel(ox, oy, oz);
            if (outVox.IsAir)
            {
                voxelWorld.SetVoxel(ox, oy, oz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    brineTempK,
                    0,
                    fluidVolume: transferVol));
                sluiceTransferAccumKg = MathF.Max(0.0f, sluiceTransferAccumKg - 30.0f);
            }
            else if (IsWaterMaterial(outVox.Material) && outVox.FluidVolume < 245)
            {
                byte nextOut = (byte)Math.Min(255, outVox.FluidVolume + transferVol);
                voxelWorld.SetVoxel(ox, oy, oz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    brineTempK,
                    outVox.Bioluminescence,
                    fluidVolume: nextOut));
                sluiceTransferAccumKg = MathF.Max(0.0f, sluiceTransferAccumKg - 30.0f);
            }
            else
            {
                sluiceTransferAccumKg = MathF.Min(sluiceTransferAccumKg, 120.0f);
            }
        }

        if (deIceSlushAccumKg >= 4.0f)
        {
            Vector3 paddlePos = ComputePaddlePosition(in node);
            int dx = (int)MathF.Floor(paddlePos.X);
            int dy = (int)MathF.Floor(paddlePos.Y);
            int dz = (int)MathF.Floor(paddlePos.Z);
            Voxel slushVox = voxelWorld.GetVoxel(dx, dy, dz);
            if (slushVox.IsAir)
            {
                voxelWorld.SetVoxel(dx, dy, dz, Voxel.CreateFluid(
                    MaterialId.LiquidWater,
                    brineTempK,
                    0,
                    fluidVolume: 24));
            }
            deIceSlushAccumKg = MathF.Max(0.0f, deIceSlushAccumKg - 4.0f);
        }
    }

    private static void CoupleWheelToHydrology(
        in GlacierBrineWaterwheelNode node,
        DfPressurizedHydrologyEngine hydrology,
        int offsetX,
        int offsetY,
        int offsetZ)
    {
        if (node.SluiceMassFlowKgPerSec <= 0.1f)
        {
            return;
        }

        Vector3 outfall = ComputeSluiceOutfallPosition(in node);
        int hx = (int)MathF.Floor(outfall.X) - offsetX;
        int hy = (int)MathF.Floor(outfall.Y) - offsetY;
        int hz = (int)MathF.Floor(outfall.Z) - offsetZ;
        if (!hydrology.InBounds(hx, hy, hz))
        {
            return;
        }

        ref DfPressurizedFluidCell outCell = ref hydrology.GetCell(hx, hy, hz);
        if (outCell.IsSolid)
        {
            return;
        }

        byte addDepth = node.SluiceMassFlowKgPerSec > 160.0f ? (byte)2 : (byte)1;
        hydrology.AddWater(hx, hy, hz, addDepth);

        float jetSpeed = Math.Clamp(node.SluiceFlowVelocityMps, 0.25f, 12.0f);
        outCell.FlowVelocityX = node.FlowDirection.X * jetSpeed;
        outCell.FlowVelocityZ = node.FlowDirection.Z * jetSpeed;
        outCell.FlowVelocityY = -0.45f;
        outCell.PressureHeadKPa = Math.Clamp(
            MathF.Max(outCell.PressureHeadKPa, node.SluiceHeadMeters * 9.81f),
            0.0f,
            1500.0f);
    }

    private static void EmitWheelCausalFlux(
        in GlacierBrineWaterwheelNode node,
        CausalFluxBus fluxBus,
        ulong microTickIndex,
        ref float fluxAccum)
    {
        if (node.SluiceMassFlowKgPerSec >= 8.0f && (microTickIndex % 12UL) == 0UL)
        {
            Vector3 outfall = ComputeSluiceOutfallPosition(in node);
            fluxBus.Emit(CausalFluxQuantum.Create(
                outfall,
                Math.Clamp(node.SluiceMassFlowKgPerSec * 0.022f, 0.4f, 7.0f),
                6.0f,
                microTickIndex,
                CausalFluxKind.HydrologyPressure,
                SourcePillarId));
        }

        if (node.DeIcerScrapeRateKgPerSec > 0.35f)
        {
            fluxAccum += (0.8f + (node.DeIcerScrapeRateKgPerSec * 0.25f)) * FixedDeltaTime;
            if (fluxAccum >= 0.30f)
            {
                fluxAccum -= 0.30f;
                Vector3 paddlePos = ComputePaddlePosition(in node);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    paddlePos,
                    Math.Clamp(0.6f + (node.DeIcerScrapeRateKgPerSec * 0.15f), 0.5f, 4.5f),
                    4.5f,
                    microTickIndex,
                    CausalFluxKind.KineticShockwave,
                    SourcePillarId));
            }
        }

        if (node.FrostMillPowerWatts >= 40.0f && (microTickIndex % 15UL) == 0UL)
        {
            Vector3 millPos = ComputeFrostMillPosition(in node);
            fluxBus.Emit(CausalFluxQuantum.Create(
                millPos,
                Math.Clamp(node.FrostMillPowerWatts * 0.004f, 0.4f, 5.5f),
                5.5f,
                microTickIndex,
                CausalFluxKind.KineticShockwave,
                SourcePillarId));
        }
    }
}
