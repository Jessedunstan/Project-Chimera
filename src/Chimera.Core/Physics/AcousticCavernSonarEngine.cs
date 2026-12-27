using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Semantic acoustic echo classification derived from <see cref="MaterialRegistry"/>
/// impedance contrast and voxel phase state.
/// </summary>
public enum AcousticEchoCategory : byte
{
    None = 0,
    VoidCavity = 1,
    RockWall = 2,
    OreVein = 3,
    CrystalStrata = 4,
    FluidPocket = 5,
    MetalStructure = 6,
    SoilOrOrganic = 7
}

/// <summary>
/// Unmanaged 4-byte packed state for a single acoustic cavern sonar transducer node.
/// Pure C#, zero heap allocations inside <see cref="AcousticCavernSonarEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcousticSonarNode : IEquatable<AcousticSonarNode>
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 AimDirection;
    public float PingFrequencyHz;
    public float MaxRangeMeters;
    public float LastPingEnergyJ;
    public float MeanEchoTimeOfFlightMs;
    public float NearestWallDistanceM;
    public float FarthestVoidSpanM;
    public float EstimatedCavernVolumeM3;
    public float MeanAcousticImpedanceMRayl;
    public float PeakReflectivity01;
    public float OreAnomalyScore01;
    public float CrystalAnomalyScore01;
    public float FluidPocketScore01;
    public float AttenuationDbPerMeter;
    public int LastRayHitCount;
    public int VoidRayCount;
    public int OreHitCount;
    public int CrystalHitCount;
    public int FluidHitCount;
    public ulong LastPingTick;
    public bool AutoPingEnabled;
    public bool IsActive;

    public readonly bool Equals(AcousticSonarNode other) =>
        NodeId == other.NodeId &&
        Position.Equals(other.Position) &&
        AimDirection.Equals(other.AimDirection) &&
        PingFrequencyHz.Equals(other.PingFrequencyHz) &&
        MaxRangeMeters.Equals(other.MaxRangeMeters) &&
        LastPingEnergyJ.Equals(other.LastPingEnergyJ) &&
        MeanEchoTimeOfFlightMs.Equals(other.MeanEchoTimeOfFlightMs) &&
        NearestWallDistanceM.Equals(other.NearestWallDistanceM) &&
        FarthestVoidSpanM.Equals(other.FarthestVoidSpanM) &&
        EstimatedCavernVolumeM3.Equals(other.EstimatedCavernVolumeM3) &&
        MeanAcousticImpedanceMRayl.Equals(other.MeanAcousticImpedanceMRayl) &&
        PeakReflectivity01.Equals(other.PeakReflectivity01) &&
        OreAnomalyScore01.Equals(other.OreAnomalyScore01) &&
        CrystalAnomalyScore01.Equals(other.CrystalAnomalyScore01) &&
        FluidPocketScore01.Equals(other.FluidPocketScore01) &&
        AttenuationDbPerMeter.Equals(other.AttenuationDbPerMeter) &&
        LastRayHitCount == other.LastRayHitCount &&
        VoidRayCount == other.VoidRayCount &&
        OreHitCount == other.OreHitCount &&
        CrystalHitCount == other.CrystalHitCount &&
        FluidHitCount == other.FluidHitCount &&
        LastPingTick == other.LastPingTick &&
        AutoPingEnabled == other.AutoPingEnabled &&
        IsActive == other.IsActive;

    public override readonly bool Equals(object? obj) => obj is AcousticSonarNode other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(NodeId);
        hash.Add(Position);
        hash.Add(PingFrequencyHz);
        hash.Add(EstimatedCavernVolumeM3);
        hash.Add(OreAnomalyScore01);
        hash.Add(LastPingTick);
        hash.Add(IsActive);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Unmanaged 4-byte packed 3D acoustic echo tomograph sample recorded from a ray reflection.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcousticSonarEchoPoint : IEquatable<AcousticSonarEchoPoint>
{
    public uint SourceNodeId;
    public Vector3 HitPosition;
    public Vector3 SurfaceNormal;
    public float RangeMeters;
    public float TimeOfFlightMs;
    public float AcousticImpedanceMRayl;
    public float Reflectivity01;
    public float EchoAmplitude01;
    public float MediumSoundSpeedMps;
    public MaterialId HitMaterial;
    public AcousticEchoCategory Category;
    public ulong PingTick;

    public readonly bool Equals(AcousticSonarEchoPoint other) =>
        SourceNodeId == other.SourceNodeId &&
        HitPosition.Equals(other.HitPosition) &&
        SurfaceNormal.Equals(other.SurfaceNormal) &&
        RangeMeters.Equals(other.RangeMeters) &&
        TimeOfFlightMs.Equals(other.TimeOfFlightMs) &&
        AcousticImpedanceMRayl.Equals(other.AcousticImpedanceMRayl) &&
        Reflectivity01.Equals(other.Reflectivity01) &&
        EchoAmplitude01.Equals(other.EchoAmplitude01) &&
        MediumSoundSpeedMps.Equals(other.MediumSoundSpeedMps) &&
        HitMaterial == other.HitMaterial &&
        Category == other.Category &&
        PingTick == other.PingTick;

    public override readonly bool Equals(object? obj) => obj is AcousticSonarEchoPoint other && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(SourceNodeId, HitPosition, RangeMeters, AcousticImpedanceMRayl, HitMaterial, Category, PingTick);
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="AcousticCavernSonarEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcousticSonarSnapshotFrame : IEquatable<AcousticSonarSnapshotFrame>
{
    public ulong MicroTickIndex;
    public ulong TotalPingsEmitted;
    public int ActiveNodeCount;
    public int TotalEchoCount;
    public int TotalVoidRays;
    public int TotalOreAnomalies;
    public int TotalCrystalAnomalies;
    public int TotalFluidPockets;
    public int FogCellsRevealed;
    public float EstimatedMappedVoidM3;
    public float MeanEchoTimeOfFlightMs;
    public float MeanImpedanceMRayl;
    public float PeakOreAnomalyScore01;
    public float NearestObstacleDistanceM;

    public readonly bool Equals(AcousticSonarSnapshotFrame other) =>
        MicroTickIndex == other.MicroTickIndex &&
        TotalPingsEmitted == other.TotalPingsEmitted &&
        ActiveNodeCount == other.ActiveNodeCount &&
        TotalEchoCount == other.TotalEchoCount &&
        TotalVoidRays == other.TotalVoidRays &&
        TotalOreAnomalies == other.TotalOreAnomalies &&
        TotalCrystalAnomalies == other.TotalCrystalAnomalies &&
        TotalFluidPockets == other.TotalFluidPockets &&
        FogCellsRevealed == other.FogCellsRevealed &&
        EstimatedMappedVoidM3.Equals(other.EstimatedMappedVoidM3) &&
        MeanEchoTimeOfFlightMs.Equals(other.MeanEchoTimeOfFlightMs) &&
        MeanImpedanceMRayl.Equals(other.MeanImpedanceMRayl) &&
        PeakOreAnomalyScore01.Equals(other.PeakOreAnomalyScore01) &&
        NearestObstacleDistanceM.Equals(other.NearestObstacleDistanceM);

    public override readonly bool Equals(object? obj) => obj is AcousticSonarSnapshotFrame other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(MicroTickIndex);
        hash.Add(TotalPingsEmitted);
        hash.Add(ActiveNodeCount);
        hash.Add(TotalEchoCount);
        hash.Add(TotalOreAnomalies);
        hash.Add(EstimatedMappedVoidM3);
        hash.Add(MeanEchoTimeOfFlightMs);
        hash.Add(NearestObstacleDistanceM);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Reference-typed double-buffered snapshot packet published by <see cref="AcousticCavernSonarEngine"/>
/// for lock-free Godot presentation consumption with 0-byte steady-state GC.
/// </summary>
public sealed class AcousticSonarSnapshotBuffer
{
    public AcousticSonarSnapshotFrame Summary;
    public readonly AcousticSonarNode[] Nodes = new AcousticSonarNode[AcousticCavernSonarEngine.MaxSonarNodes];
    public readonly AcousticSonarEchoPoint[] EchoPoints = new AcousticSonarEchoPoint[AcousticCavernSonarEngine.MaxEchoRingCapacity];
    public int NodeCount;
    public int EchoCount;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic acoustic cavern sonar &amp; subterranean echolocation tomography engine.
/// Emits 26-ray isotropic 3D acoustic pings via <see cref="VoxelRaycast.Cast"/> (airborne/fluid) and
/// zero-alloc rockborne P-wave DDA traversal against <see cref="IVoxelVolume"/>, computes speed-of-sound
/// two-way time-of-flight, frequency-dependent attenuation, and <see cref="MaterialRegistry"/> Rayleigh
/// acoustic impedance reflection (<c>R = |Z2 - Z1| / (Z2 + Z1)</c>), maps cavern void volume and
/// ore/crystal/fluid anomalies, and optionally reveals echoes to <see cref="SubterraneanFogOfWarEngine"/>.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class AcousticCavernSonarEngine
{
    public const int MaxSonarNodes = 16;
    public const int RaysPerPing = 26;
    public const int MaxEchoRingCapacity = 256;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float DefaultPingFrequencyHz = 18000.0f;
    public const float MinPingFrequencyHz = 2000.0f;
    public const float MaxPingFrequencyHz = 45000.0f;
    public const float DefaultMaxRangeMeters = 48.0f;
    public const float MinRangeMeters = 4.0f;
    public const float MaxRangeMetersLimit = 96.0f;
    public const float DefaultPingEnergyJ = 25.0f;
    public const ulong DefaultAutoPingIntervalTicks = 90UL;

    // SI acoustic medium constants (293.15 K air, freshwater/brine, rock baseline)
    public const float AirDensityKgM3 = 1.204f;
    public const float AirSoundSpeedMps = 343.2f;
    public const float AirImpedanceRayl = AirDensityKgM3 * AirSoundSpeedMps;
    public const float WaterDensityKgM3 = 1000.0f;
    public const float WaterSoundSpeedMps = 1482.0f;
    public const float WaterImpedanceRayl = WaterDensityKgM3 * WaterSoundSpeedMps;
    public const float BaselineRockSoundSpeedMps = 4500.0f;
    public const float BaselineRockImpedanceRayl = 2650.0f * BaselineRockSoundSpeedMps;

    private const float RockborneContrastThreshold = 0.15f;
    private const float MinEchoAmplitudeThreshold = 0.01f;

    private static readonly Vector3[] UnitRayDirections = BuildIsotropic26Directions();

    private readonly ContiguousBuffer<AcousticSonarNode> _nodes;
    private readonly float[] _pendingPingEnergyJ;
    private readonly AcousticSonarEchoPoint[] _echoRing;
    private int _echoWriteCursor;
    private int _echoCount;
    private ulong _totalPingsEmitted;
    private int _fogCellsRevealed;

    private readonly AcousticSonarSnapshotBuffer[] _snapshotBuffers;
    private readonly DoubleBufferedSnapshot<AcousticSonarSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;
    private uint _nextNodeId;
    private AcousticSonarSnapshotFrame _latestSnapshot;

    public AcousticCavernSonarEngine()
    {
        _nodes = new ContiguousBuffer<AcousticSonarNode>(MaxSonarNodes);
        _pendingPingEnergyJ = new float[MaxSonarNodes];
        _echoRing = new AcousticSonarEchoPoint[MaxEchoRingCapacity];
        _snapshotBuffers = new[]
        {
            new AcousticSonarSnapshotBuffer(),
            new AcousticSonarSnapshotBuffer()
        };
        _snapshotBuffer = new DoubleBufferedSnapshot<AcousticSonarSnapshotBuffer>(_snapshotBuffers[0]);
        _nextNodeId = 1u;
    }

    public int NodeCount => _nodes.Count;
    public int EchoCount => _echoCount;
    public ulong TotalPingsEmitted => _totalPingsEmitted;
    public AcousticSonarSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<AcousticSonarSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<AcousticSonarNode> Nodes => _nodes.AsReadOnlySpan();
    public ReadOnlySpan<AcousticSonarEchoPoint> EchoPoints => _echoRing.AsSpan(0, _echoCount);

    /// <summary>
    /// Registers an acoustic cavern sonar transducer array at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxSonarNodes"/> is reached.
    /// </summary>
    public uint RegisterNode(
        Vector3 position,
        float pingFrequencyHz = DefaultPingFrequencyHz,
        float maxRangeMeters = DefaultMaxRangeMeters,
        bool autoPingEnabled = true)
    {
        if (_nodes.Count >= MaxSonarNodes)
        {
            return 0u;
        }

        Vector3 safePos = SanitizeVector(position);
        float safeFreq = float.IsFinite(pingFrequencyHz)
            ? Math.Clamp(pingFrequencyHz, MinPingFrequencyHz, MaxPingFrequencyHz)
            : DefaultPingFrequencyHz;
        float safeRange = float.IsFinite(maxRangeMeters)
            ? Math.Clamp(maxRangeMeters, MinRangeMeters, MaxRangeMetersLimit)
            : DefaultMaxRangeMeters;

        uint id = _nextNodeId++;
        int slot = _nodes.Count;
        _pendingPingEnergyJ[slot] = 0.0f;

        _nodes.Add(new AcousticSonarNode
        {
            NodeId = id,
            Position = safePos,
            AimDirection = new Vector3(0.0f, 0.0f, -1.0f),
            PingFrequencyHz = safeFreq,
            MaxRangeMeters = safeRange,
            LastPingEnergyJ = 0.0f,
            MeanEchoTimeOfFlightMs = 0.0f,
            NearestWallDistanceM = safeRange,
            FarthestVoidSpanM = 0.0f,
            EstimatedCavernVolumeM3 = 0.0f,
            MeanAcousticImpedanceMRayl = 0.0f,
            PeakReflectivity01 = 0.0f,
            OreAnomalyScore01 = 0.0f,
            CrystalAnomalyScore01 = 0.0f,
            FluidPocketScore01 = 0.0f,
            AttenuationDbPerMeter = ComputeAttenuationDbPerMeter(safeFreq, isFluid: false, isSolidRock: false),
            LastRayHitCount = 0,
            VoidRayCount = 0,
            OreHitCount = 0,
            CrystalHitCount = 0,
            FluidHitCount = 0,
            LastPingTick = 0UL,
            AutoPingEnabled = autoPingEnabled,
            IsActive = true
        });

        return id;
    }

    public bool SetAimDirection(uint nodeId, Vector3 aimDirection)
    {
        if (!IsFiniteVector(aimDirection) || aimDirection.LengthSquared() < 1.0e-6f)
        {
            return false;
        }

        Vector3 normalized = Vector3.Normalize(aimDirection);
        Span<AcousticSonarNode> span = _nodes.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].NodeId == nodeId)
            {
                span[i].AimDirection = normalized;
                return true;
            }
        }

        return false;
    }

    public bool SetPingFrequency(uint nodeId, float pingFrequencyHz)
    {
        if (!float.IsFinite(pingFrequencyHz))
        {
            return false;
        }

        float clamped = Math.Clamp(pingFrequencyHz, MinPingFrequencyHz, MaxPingFrequencyHz);
        Span<AcousticSonarNode> span = _nodes.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].NodeId == nodeId)
            {
                span[i].PingFrequencyHz = clamped;
                return true;
            }
        }

        return false;
    }

    public bool SetMaxRange(uint nodeId, float maxRangeMeters)
    {
        if (!float.IsFinite(maxRangeMeters))
        {
            return false;
        }

        float clamped = Math.Clamp(maxRangeMeters, MinRangeMeters, MaxRangeMetersLimit);
        Span<AcousticSonarNode> span = _nodes.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].NodeId == nodeId)
            {
                span[i].MaxRangeMeters = clamped;
                return true;
            }
        }

        return false;
    }

    public bool SetAutoPing(uint nodeId, bool enabled)
    {
        Span<AcousticSonarNode> span = _nodes.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].NodeId == nodeId)
            {
                span[i].AutoPingEnabled = enabled;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Queues an acoustic ping burst (Joules) on <paramref name="nodeId"/> to execute on the next 60 Hz step.
    /// </summary>
    public bool PingNode(uint nodeId, float pingEnergyJ = DefaultPingEnergyJ)
    {
        if (!float.IsFinite(pingEnergyJ) || pingEnergyJ <= 0.0f)
        {
            return false;
        }

        ReadOnlySpan<AcousticSonarNode> span = _nodes.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].NodeId == nodeId && span[i].IsActive)
            {
                _pendingPingEnergyJ[i] = Math.Clamp(MathF.Max(_pendingPingEnergyJ[i], pingEnergyJ), 0.5f, 500.0f);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Queues an acoustic ping burst (Joules) on all active sonar nodes. Returns the number queued.
    /// </summary>
    public int PingAll(float pingEnergyJ = DefaultPingEnergyJ)
    {
        if (!float.IsFinite(pingEnergyJ) || pingEnergyJ <= 0.0f)
        {
            return 0;
        }

        float clamped = Math.Clamp(pingEnergyJ, 0.5f, 500.0f);
        int count = 0;
        ReadOnlySpan<AcousticSonarNode> span = _nodes.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (!span[i].IsActive) continue;
            _pendingPingEnergyJ[i] = MathF.Max(_pendingPingEnergyJ[i], clamped);
            count++;
        }

        return count;
    }

    public bool TryGetNode(uint nodeId, out AcousticSonarNode node)
    {
        ReadOnlySpan<AcousticSonarNode> span = _nodes.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].NodeId == nodeId)
            {
                node = span[i];
                return true;
            }
        }

        node = default;
        return false;
    }

    public int CopyNodesTo(Span<AcousticSonarNode> destination)
    {
        ReadOnlySpan<AcousticSonarNode> span = _nodes.AsReadOnlySpan();
        int count = Math.Min(span.Length, destination.Length);
        span.Slice(0, count).CopyTo(destination);
        return count;
    }

    public int CopyEchoPointsTo(Span<AcousticSonarEchoPoint> destination)
    {
        int count = Math.Min(_echoCount, destination.Length);
        _echoRing.AsSpan(0, count).CopyTo(destination);
        return count;
    }

    public void ClearEchoes()
    {
        _echoWriteCursor = 0;
        _echoCount = 0;
        _fogCellsRevealed = 0;
        Array.Clear(_echoRing, 0, _echoRing.Length);
    }

    public void Reset()
    {
        _nodes.Clear();
        Array.Clear(_pendingPingEnergyJ, 0, _pendingPingEnergyJ.Length);
        ClearEchoes();
        _totalPingsEmitted = 0UL;
        _nextNodeId = 1u;
        _latestSnapshot = default;

        _snapshotBufferIdx ^= 1;
        AcousticSonarSnapshotBuffer buf = _snapshotBuffers[_snapshotBufferIdx];
        buf.Summary = default;
        buf.NodeCount = 0;
        buf.EchoCount = 0;
        buf.Initialized = true;
        _snapshotBuffer.Publish(buf);
    }

    /// <summary>
    /// Computes material acoustic impedance <c>Z = rho * c</c> (Rayls), Rayleigh normal-incidence
    /// reflection coefficient <c>|Z2 - Z1| / (Z2 + Z1)</c>, and semantic <see cref="AcousticEchoCategory"/>
    /// from <see cref="MaterialRegistry"/> properties. Zero heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeMaterialAcousticReflection(
        MaterialId materialId,
        bool isFluidVoxel,
        float incidentImpedanceRayl,
        out float targetImpedanceRayl,
        out float reflectivity01,
        out AcousticEchoCategory category)
    {
        if (materialId == MaterialId.None)
        {
            targetImpedanceRayl = AirImpedanceRayl;
            float airDenom = targetImpedanceRayl + MathF.Max(1.0f, incidentImpedanceRayl);
            reflectivity01 = Math.Clamp(MathF.Abs(targetImpedanceRayl - incidentImpedanceRayl) / airDenom, 0.05f, 1.0f);
            category = AcousticEchoCategory.VoidCavity;
            return;
        }

        if (isFluidVoxel)
        {
            targetImpedanceRayl = materialId == MaterialId.LiquidMagma ? WaterImpedanceRayl * 2.15f : WaterImpedanceRayl;
            float fluidDenom = targetImpedanceRayl + MathF.Max(1.0f, incidentImpedanceRayl);
            reflectivity01 = Math.Clamp(MathF.Abs(targetImpedanceRayl - incidentImpedanceRayl) / fluidDenom, 0.05f, 1.0f);
            category = AcousticEchoCategory.FluidPocket;
            return;
        }

        if (!MaterialRegistry.TryGetProperties(materialId, out RawMaterialProperties props))
        {
            targetImpedanceRayl = BaselineRockImpedanceRayl;
            float fallbackDenom = targetImpedanceRayl + MathF.Max(1.0f, incidentImpedanceRayl);
            reflectivity01 = Math.Clamp(MathF.Abs(targetImpedanceRayl - incidentImpedanceRayl) / fallbackDenom, 0.05f, 1.0f);
            category = AcousticEchoCategory.RockWall;
            return;
        }

        float density = MathF.Max(1.0f, props.SolidDensity);
        float modulusPa = MathF.Max(props.CompressiveYoungsModulusPa, props.TensileYoungsModulusPa);
        float matSpeed = modulusPa > 1.0f
            ? MathF.Sqrt(modulusPa / density)
            : MathF.Max(100.0f, props.AcousticSpeedMs);

        targetImpedanceRayl = density * matSpeed;
        float denom = targetImpedanceRayl + MathF.Max(1.0f, incidentImpedanceRayl);
        float rawRefl = denom > 1.0f ? MathF.Abs(targetImpedanceRayl - incidentImpedanceRayl) / denom : 0.5f;

        category = ClassifyMaterialCategory(materialId, props.Category);

        // Porous soils & organics scatter/absorb acoustic energy, damping specular echo return
        float categoryGain = category switch
        {
            AcousticEchoCategory.CrystalStrata => 1.0f,
            AcousticEchoCategory.MetalStructure => 1.0f,
            AcousticEchoCategory.OreVein => 0.96f,
            AcousticEchoCategory.SoilOrOrganic => 0.42f,
            _ => 0.88f
        };

        reflectivity01 = Math.Clamp(rawRefl * categoryGain, 0.05f, 1.0f);
    }

    /// <summary>
    /// Advances all active sonar nodes by one deterministic 60 Hz tick, firing manual or auto-ping
    /// 26-ray acoustic sweeps against <paramref name="voxelVolume"/>, updating void/ore tomography,
    /// revealing echoes in <paramref name="fogOfWar"/> when supplied, and publishing the lock-free
    /// <see cref="DoubleBufferedSnapshot{T}"/>. Strictly 0-byte steady-state GC.
    /// </summary>
    public AcousticSonarSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        SubterraneanFogOfWarEngine? fogOfWar = null)
    {
        Span<AcousticSonarNode> nodes = _nodes.AsSpan();

        int activeCount = 0;
        int totalVoidRays = 0;
        int totalOreAnomalies = 0;
        int totalCrystalAnomalies = 0;
        int totalFluidPockets = 0;
        float totalMappedVoidM3 = 0.0f;
        float sumTofMs = 0.0f;
        float sumImpedanceMRayl = 0.0f;
        float peakOreScore = 0.0f;
        float nearestObstacleM = float.MaxValue;

        for (int i = 0; i < nodes.Length; i++)
        {
            ref AcousticSonarNode node = ref nodes[i];
            if (!node.IsActive)
            {
                continue;
            }

            activeCount++;

            bool manualPing = _pendingPingEnergyJ[i] > 0.0f;
            float pingEnergyJ = manualPing ? _pendingPingEnergyJ[i] : DefaultPingEnergyJ;
            _pendingPingEnergyJ[i] = 0.0f;

            bool autoDue = node.AutoPingEnabled &&
                           (node.LastPingTick == 0UL ||
                            (microTickIndex >= node.LastPingTick &&
                             (microTickIndex - node.LastPingTick) >= DefaultAutoPingIntervalTicks));

            if (manualPing || autoDue)
            {
                ExecuteSonarSweep(ref node, pingEnergyJ, microTickIndex, voxelVolume, fogOfWar);
            }

            totalVoidRays += node.VoidRayCount;
            totalOreAnomalies += node.OreHitCount;
            totalCrystalAnomalies += node.CrystalHitCount;
            totalFluidPockets += node.FluidHitCount;
            totalMappedVoidM3 += node.EstimatedCavernVolumeM3;
            sumTofMs += node.MeanEchoTimeOfFlightMs;
            sumImpedanceMRayl += node.MeanAcousticImpedanceMRayl;
            if (node.OreAnomalyScore01 > peakOreScore) peakOreScore = node.OreAnomalyScore01;
            if (node.NearestWallDistanceM < nearestObstacleM) nearestObstacleM = node.NearestWallDistanceM;
        }

        if (nearestObstacleM == float.MaxValue)
        {
            nearestObstacleM = 0.0f;
        }

        _latestSnapshot = new AcousticSonarSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            TotalPingsEmitted = _totalPingsEmitted,
            ActiveNodeCount = activeCount,
            TotalEchoCount = _echoCount,
            TotalVoidRays = totalVoidRays,
            TotalOreAnomalies = totalOreAnomalies,
            TotalCrystalAnomalies = totalCrystalAnomalies,
            TotalFluidPockets = totalFluidPockets,
            FogCellsRevealed = _fogCellsRevealed,
            EstimatedMappedVoidM3 = totalMappedVoidM3,
            MeanEchoTimeOfFlightMs = activeCount > 0 ? sumTofMs / activeCount : 0.0f,
            MeanImpedanceMRayl = activeCount > 0 ? sumImpedanceMRayl / activeCount : 0.0f,
            PeakOreAnomalyScore01 = peakOreScore,
            NearestObstacleDistanceM = nearestObstacleM
        };

        PublishDoubleBufferedSnapshotLocked();
        return _latestSnapshot;
    }

    private void ExecuteSonarSweep(
        ref AcousticSonarNode node,
        float pingEnergyJ,
        ulong microTickIndex,
        IVoxelVolume? voxelVolume,
        SubterraneanFogOfWarEngine? fogOfWar)
    {
        node.LastPingTick = microTickIndex;
        node.LastPingEnergyJ = pingEnergyJ;
        _totalPingsEmitted++;

        if (voxelVolume == null)
        {
            node.LastRayHitCount = 0;
            node.VoidRayCount = RaysPerPing;
            node.OreHitCount = 0;
            node.CrystalHitCount = 0;
            node.FluidHitCount = 0;
            node.NearestWallDistanceM = node.MaxRangeMeters;
            node.FarthestVoidSpanM = node.MaxRangeMeters;
            node.MeanEchoTimeOfFlightMs = 0.0f;
            node.MeanAcousticImpedanceMRayl = 0.0f;
            node.PeakReflectivity01 = 0.0f;
            node.OreAnomalyScore01 = 0.0f;
            node.CrystalAnomalyScore01 = 0.0f;
            node.FluidPocketScore01 = 0.0f;
            node.EstimatedCavernVolumeM3 = (4.0f / 3.0f) * MathF.PI * node.MaxRangeMeters * node.MaxRangeMeters * node.MaxRangeMeters;
            return;
        }

        // Determine propagation medium at transducer origin (Airborne vs Fluid vs Rockborne P-wave)
        int ox = (int)MathF.Floor(node.Position.X);
        int oy = (int)MathF.Floor(node.Position.Y);
        int oz = (int)MathF.Floor(node.Position.Z);
        Voxel originVoxel = voxelVolume.GetVoxel(ox, oy, oz);

        bool originInFluid = originVoxel.IsFluid && !originVoxel.IsSolid;
        bool originInSolid = originVoxel.IsSolid;

        float mediumSpeedMps;
        float mediumImpedanceRayl;
        if (originInFluid)
        {
            mediumSpeedMps = WaterSoundSpeedMps;
            mediumImpedanceRayl = WaterImpedanceRayl;
        }
        else if (originInSolid)
        {
            ComputeMaterialAcousticReflection(
                originVoxel.Material,
                isFluidVoxel: false,
                AirImpedanceRayl,
                out mediumImpedanceRayl,
                out _,
                out _);
            float originDensity = MaterialRegistry.TryGetProperties(originVoxel.Material, out RawMaterialProperties op)
                ? MathF.Max(1.0f, op.SolidDensity)
                : 2650.0f;
            mediumSpeedMps = Math.Clamp(mediumImpedanceRayl / originDensity, 1200.0f, 8500.0f);
        }
        else
        {
            float tempRatio = originVoxel.TemperatureK > 100
                ? Math.Clamp(originVoxel.TemperatureK / 293.15f, 0.5f, 4.0f)
                : 1.0f;
            mediumSpeedMps = AirSoundSpeedMps * MathF.Sqrt(tempRatio);
            mediumImpedanceRayl = AirDensityKgM3 * mediumSpeedMps;
        }

        float alphaDbPerM = ComputeAttenuationDbPerMeter(node.PingFrequencyHz, originInFluid, originInSolid);
        float alphaNpPerM = alphaDbPerM * 0.11512925f; // ln(10)/20
        node.AttenuationDbPerMeter = alphaDbPerM;

        float energyBoost = Math.Clamp(MathF.Sqrt(pingEnergyJ / DefaultPingEnergyJ), 0.35f, 4.0f);
        float maxRange = node.MaxRangeMeters;

        int hitCount = 0;
        int voidRays = 0;
        int oreHits = 0;
        int crystalHits = 0;
        int fluidHits = 0;
        float nearestDist = maxRange;
        float farthestSpan = 0.0f;
        float tofSumMs = 0.0f;
        float impedanceSumMRayl = 0.0f;
        float peakRefl = 0.0f;
        float oreWeightSum = 0.0f;
        float crystalWeightSum = 0.0f;
        float fluidWeightSum = 0.0f;
        float radiusCubedSum = 0.0f;

        // Build orthonormal basis around AimDirection so directional orientation rotates the 26-ray array cleanly
        Vector3 aimFwd = node.AimDirection.LengthSquared() > 1.0e-6f
            ? Vector3.Normalize(node.AimDirection)
            : new Vector3(0.0f, 0.0f, -1.0f);
        Vector3 upRef = MathF.Abs(aimFwd.Y) < 0.95f ? Vector3.UnitY : Vector3.UnitZ;
        Vector3 aimRight = Vector3.Normalize(Vector3.Cross(aimFwd, upRef));
        Vector3 aimUp = Vector3.Cross(aimRight, aimFwd);

        for (int r = 0; r < UnitRayDirections.Length; r++)
        {
            Vector3 localDir = UnitRayDirections[r];
            Vector3 rayDir = Vector3.Normalize(
                (aimRight * localDir.X) +
                (aimUp * localDir.Y) +
                (aimFwd * -localDir.Z));

            bool hasEcho;
            Vector3 hitPos;
            Vector3 hitNormal;
            float hitDist;
            int hitVx, hitVy, hitVz;
            Voxel hitVoxel;

            if (originInSolid)
            {
                hasEcho = CastRockborneRay(
                    voxelVolume,
                    node.Position,
                    rayDir,
                    maxRange,
                    originVoxel.Material,
                    mediumImpedanceRayl,
                    out hitPos,
                    out hitNormal,
                    out hitDist,
                    out hitVx,
                    out hitVy,
                    out hitVz,
                    out hitVoxel);
            }
            else
            {
                hasEcho = VoxelRaycast.Cast(voxelVolume, node.Position, rayDir, maxRange, out VoxelRaycastHit rayHit, hitFluids: true);
                if (hasEcho)
                {
                    hitDist = MathF.Max(0.25f, rayHit.Distance);
                    hitPos = node.Position + (rayDir * hitDist);
                    hitNormal = rayHit.Normal;
                    hitVx = rayHit.VoxelX;
                    hitVy = rayHit.VoxelY;
                    hitVz = rayHit.VoxelZ;
                    hitVoxel = rayHit.Voxel;
                }
                else
                {
                    hitDist = maxRange;
                    hitPos = node.Position + (rayDir * maxRange);
                    hitNormal = -rayDir;
                    hitVx = (int)MathF.Floor(hitPos.X);
                    hitVy = (int)MathF.Floor(hitPos.Y);
                    hitVz = (int)MathF.Floor(hitPos.Z);
                    hitVoxel = Voxel.Air;
                }
            }

            if (!hasEcho)
            {
                voidRays++;
                if (maxRange > farthestSpan) farthestSpan = maxRange;
                radiusCubedSum += maxRange * maxRange * maxRange;
                continue;
            }

            // Two-way echo time of flight (ms): ToF = 2 * d / c * 1000
            float tofMs = (2.0f * hitDist / MathF.Max(1.0f, mediumSpeedMps)) * 1000.0f;

            ComputeMaterialAcousticReflection(
                hitVoxel.Material,
                hitVoxel.IsFluid && !hitVoxel.IsSolid,
                mediumImpedanceRayl,
                out float targetZRayl,
                out float reflectivity01,
                out AcousticEchoCategory category);

            // Round-trip attenuation: geometric spherical spreading + exponential medium absorption
            float spreading = 1.0f / (1.0f + (hitDist * hitDist * 0.035f));
            float absorption = MathF.Exp(-alphaNpPerM * (2.0f * hitDist));
            float echoAmplitude01 = Math.Clamp(reflectivity01 * spreading * absorption * energyBoost, 0.0f, 1.0f);

            if (echoAmplitude01 < MinEchoAmplitudeThreshold)
            {
                voidRays++;
                radiusCubedSum += hitDist * hitDist * hitDist;
                continue;
            }

            hitCount++;
            if (hitDist < nearestDist) nearestDist = hitDist;
            if (hitDist > farthestSpan) farthestSpan = hitDist;
            radiusCubedSum += hitDist * hitDist * hitDist;

            tofSumMs += tofMs;
            float zMRayl = targetZRayl * 1.0e-6f;
            impedanceSumMRayl += zMRayl;
            if (reflectivity01 > peakRefl) peakRefl = reflectivity01;

            switch (category)
            {
                case AcousticEchoCategory.VoidCavity:
                    voidRays++;
                    break;
                case AcousticEchoCategory.OreVein:
                    oreHits++;
                    oreWeightSum += echoAmplitude01 * (0.65f + 0.35f * reflectivity01);
                    break;
                case AcousticEchoCategory.CrystalStrata:
                    crystalHits++;
                    crystalWeightSum += echoAmplitude01 * (0.65f + 0.35f * reflectivity01);
                    break;
                case AcousticEchoCategory.FluidPocket:
                    fluidHits++;
                    fluidWeightSum += echoAmplitude01;
                    break;
            }

            RecordEchoPoint(new AcousticSonarEchoPoint
            {
                SourceNodeId = node.NodeId,
                HitPosition = hitPos,
                SurfaceNormal = hitNormal,
                RangeMeters = hitDist,
                TimeOfFlightMs = tofMs,
                AcousticImpedanceMRayl = zMRayl,
                Reflectivity01 = reflectivity01,
                EchoAmplitude01 = echoAmplitude01,
                MediumSoundSpeedMps = mediumSpeedMps,
                HitMaterial = hitVoxel.Material,
                Category = category,
                PingTick = microTickIndex
            });

            if (fogOfWar != null && fogOfWar.GetDiscoveryState(hitVx, hitVy, hitVz) == DiscoveryState.Undiscovered)
            {
                if (fogOfWar.SetDiscoveryState(hitVx, hitVy, hitVz, DiscoveryState.ExploredFog))
                {
                    _fogCellsRevealed++;
                }
            }
        }

        // Monte-Carlo spherical sector cavern volume estimate: (4/3)*pi * mean(r^3)
        float meanRadiusCubed = radiusCubedSum / UnitRayDirections.Length;
        node.EstimatedCavernVolumeM3 = (4.0f / 3.0f) * MathF.PI * meanRadiusCubed;
        node.LastRayHitCount = hitCount;
        node.VoidRayCount = voidRays;
        node.OreHitCount = oreHits;
        node.CrystalHitCount = crystalHits;
        node.FluidHitCount = fluidHits;
        node.NearestWallDistanceM = nearestDist;
        node.FarthestVoidSpanM = farthestSpan;
        node.MeanEchoTimeOfFlightMs = hitCount > 0 ? tofSumMs / hitCount : 0.0f;
        node.MeanAcousticImpedanceMRayl = hitCount > 0 ? impedanceSumMRayl / hitCount : 0.0f;
        node.PeakReflectivity01 = peakRefl;
        node.OreAnomalyScore01 = Math.Clamp(oreWeightSum / 3.0f, 0.0f, 1.0f);
        node.CrystalAnomalyScore01 = Math.Clamp(crystalWeightSum / 3.0f, 0.0f, 1.0f);
        node.FluidPocketScore01 = Math.Clamp(fluidWeightSum / 3.0f, 0.0f, 1.0f);
    }

    private void RecordEchoPoint(in AcousticSonarEchoPoint echo)
    {
        _echoRing[_echoWriteCursor] = echo;
        _echoWriteCursor = (_echoWriteCursor + 1) % MaxEchoRingCapacity;
        if (_echoCount < MaxEchoRingCapacity)
        {
            _echoCount++;
        }
    }

    private void PublishDoubleBufferedSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        AcousticSonarSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.EchoCount = CopyEchoPointsTo(next.EchoPoints);
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    /// <summary>
    /// Zero-allocation rockborne P-wave 3D DDA traversal through solid strata until encountering
    /// a subterranean void cavity, fluid pocket, or strong impedance anomaly (ore vein / crystal cluster).
    /// </summary>
    private static bool CastRockborneRay(
        IVoxelVolume volume,
        Vector3 origin,
        Vector3 dir,
        float maxDistance,
        MaterialId startMaterial,
        float startImpedanceRayl,
        out Vector3 hitPos,
        out Vector3 hitNormal,
        out float hitDist,
        out int hitVx,
        out int hitVy,
        out int hitVz,
        out Voxel hitVoxel)
    {
        const float eps = 1.0e-6f;
        int x = (int)MathF.Floor(origin.X);
        int y = (int)MathF.Floor(origin.Y);
        int z = (int)MathF.Floor(origin.Z);

        int stepX = dir.X > eps ? 1 : (dir.X < -eps ? -1 : 0);
        int stepY = dir.Y > eps ? 1 : (dir.Y < -eps ? -1 : 0);
        int stepZ = dir.Z > eps ? 1 : (dir.Z < -eps ? -1 : 0);

        float tDeltaX = stepX != 0 ? MathF.Abs(1.0f / dir.X) : float.PositiveInfinity;
        float tDeltaY = stepY != 0 ? MathF.Abs(1.0f / dir.Y) : float.PositiveInfinity;
        float tDeltaZ = stepZ != 0 ? MathF.Abs(1.0f / dir.Z) : float.PositiveInfinity;

        float tMaxX = stepX > 0 ? ((x + 1) - origin.X) / dir.X : (stepX < 0 ? (origin.X - x) / -dir.X : float.PositiveInfinity);
        float tMaxY = stepY > 0 ? ((y + 1) - origin.Y) / dir.Y : (stepY < 0 ? (origin.Y - y) / -dir.Y : float.PositiveInfinity);
        float tMaxZ = stepZ > 0 ? ((z + 1) - origin.Z) / dir.Z : (stepZ < 0 ? (origin.Z - z) / -dir.Z : float.PositiveInfinity);

        float currentDist = 0.0f;
        Vector3 normal = -dir;

        while (currentDist <= maxDistance)
        {
            if (tMaxX < tMaxY)
            {
                if (tMaxX < tMaxZ)
                {
                    currentDist = tMaxX;
                    x += stepX;
                    tMaxX += tDeltaX;
                    normal = new Vector3(-stepX, 0.0f, 0.0f);
                }
                else
                {
                    currentDist = tMaxZ;
                    z += stepZ;
                    tMaxZ += tDeltaZ;
                    normal = new Vector3(0.0f, 0.0f, -stepZ);
                }
            }
            else
            {
                if (tMaxY < tMaxZ)
                {
                    currentDist = tMaxY;
                    y += stepY;
                    tMaxY += tDeltaY;
                    normal = new Vector3(0.0f, -stepY, 0.0f);
                }
                else
                {
                    currentDist = tMaxZ;
                    z += stepZ;
                    tMaxZ += tDeltaZ;
                    normal = new Vector3(0.0f, 0.0f, -stepZ);
                }
            }

            if (currentDist > maxDistance)
            {
                break;
            }

            Voxel v = volume.GetVoxel(x, y, z);
            if (v.IsAir || v.IsFluid)
            {
                hitDist = MathF.Max(0.25f, currentDist);
                hitPos = origin + (dir * hitDist);
                hitNormal = normal;
                hitVx = x;
                hitVy = y;
                hitVz = z;
                hitVoxel = v;
                return true;
            }

            if (v.Material != startMaterial)
            {
                ComputeMaterialAcousticReflection(
                    v.Material,
                    isFluidVoxel: false,
                    startImpedanceRayl,
                    out _,
                    out float refl01,
                    out AcousticEchoCategory cat);

                if (refl01 >= RockborneContrastThreshold ||
                    cat is AcousticEchoCategory.OreVein or AcousticEchoCategory.CrystalStrata or AcousticEchoCategory.MetalStructure)
                {
                    hitDist = MathF.Max(0.25f, currentDist);
                    hitPos = origin + (dir * hitDist);
                    hitNormal = normal;
                    hitVx = x;
                    hitVy = y;
                    hitVz = z;
                    hitVoxel = v;
                    return true;
                }
            }
        }

        hitPos = origin + (dir * maxDistance);
        hitNormal = -dir;
        hitDist = maxDistance;
        hitVx = x;
        hitVy = y;
        hitVz = z;
        hitVoxel = Voxel.Air;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static AcousticEchoCategory ClassifyMaterialCategory(MaterialId id, MaterialCategory cat)
    {
        if (id is MaterialId.RockQuartzite or MaterialId.MalachorV or MaterialId.OreSkyStone)
        {
            return AcousticEchoCategory.CrystalStrata;
        }

        return cat switch
        {
            MaterialCategory.Ore => AcousticEchoCategory.OreVein,
            MaterialCategory.Gem => AcousticEchoCategory.CrystalStrata,
            MaterialCategory.Metal => AcousticEchoCategory.MetalStructure,
            MaterialCategory.Liquid => AcousticEchoCategory.FluidPocket,
            MaterialCategory.Soil or MaterialCategory.Organic => AcousticEchoCategory.SoilOrOrganic,
            _ => AcousticEchoCategory.RockWall
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeAttenuationDbPerMeter(float frequencyHz, bool isFluid, bool isSolidRock)
    {
        float freqKhz = MathF.Max(1.0f, frequencyHz * 0.001f);
        if (isFluid)
        {
            // Underwater ultrasonic absorption is very low (~0.002 * f^1.4 dB/m)
            return Math.Clamp(0.002f * MathF.Pow(freqKhz, 1.4f), 0.001f, 0.25f);
        }

        if (isSolidRock)
        {
            // P-wave attenuation in fractured lithosphere scales linearly with frequency (1/Q)
            return Math.Clamp(0.012f * freqKhz, 0.02f, 0.85f);
        }

        // Subterranean air with humidity & suspended rock dust
        return Math.Clamp(0.008f + (0.0016f * freqKhz * freqKhz * 0.25f), 0.008f, 0.65f);
    }

    private static Vector3[] BuildIsotropic26Directions()
    {
        var dirs = new Vector3[RaysPerPing];
        int idx = 0;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0 && dz == 0) continue;
                    dirs[idx++] = Vector3.Normalize(new Vector3(dx, dy, dz));
                }
            }
        }
        return dirs;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeVector(Vector3 v) => new(
        float.IsFinite(v.X) ? v.X : 0.0f,
        float.IsFinite(v.Y) ? v.Y : 0.0f,
        float.IsFinite(v.Z) ? v.Z : 0.0f);
}
