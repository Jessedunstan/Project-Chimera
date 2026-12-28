using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Simulation;

/// <summary>
/// Unmanaged blittable telemetry header for <see cref="UnifiedPotentialField"/>,
/// embedded inside <c>WorldRenderSnapshot</c> across <c>DoubleBufferedSnapshot&lt;T&gt;</c> at 0B GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct UnifiedFieldTelemetrySnapshot : IEquatable<UnifiedFieldTelemetrySnapshot>
{
    public ulong MicroTickIndex;
    public int ActiveChunkCount;
    public int CrustalWidthX;
    public int CrustalDepthZ;
    public int ActiveCropCount;
    public int ActiveRoomCount;
    public float TotalThermalEnthalpyJ;
    public float TotalFluidAndSiltMassKg;
    public float TotalTrophicBiomassKg;
    public float TotalLyapunovEnergy;
    public float MaxEffectiveMobility;
    public float AppliedCflSubstepDt;
    public int CflSubstepsThisTick;

    public readonly bool Equals(UnifiedFieldTelemetrySnapshot other) =>
        MicroTickIndex == other.MicroTickIndex &&
        ActiveChunkCount == other.ActiveChunkCount &&
        CrustalWidthX == other.CrustalWidthX &&
        CrustalDepthZ == other.CrustalDepthZ &&
        ActiveCropCount == other.ActiveCropCount &&
        ActiveRoomCount == other.ActiveRoomCount &&
        TotalThermalEnthalpyJ.Equals(other.TotalThermalEnthalpyJ) &&
        TotalFluidAndSiltMassKg.Equals(other.TotalFluidAndSiltMassKg) &&
        TotalTrophicBiomassKg.Equals(other.TotalTrophicBiomassKg) &&
        TotalLyapunovEnergy.Equals(other.TotalLyapunovEnergy) &&
        MaxEffectiveMobility.Equals(other.MaxEffectiveMobility) &&
        AppliedCflSubstepDt.Equals(other.AppliedCflSubstepDt) &&
        CflSubstepsThisTick == other.CflSubstepsThisTick;

    public override readonly bool Equals(object? obj) => obj is UnifiedFieldTelemetrySnapshot other && Equals(other);

    public override readonly int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(MicroTickIndex);
        hash.Add(ActiveChunkCount);
        hash.Add(TotalThermalEnthalpyJ);
        hash.Add(TotalFluidAndSiltMassKg);
        hash.Add(TotalTrophicBiomassKg);
        hash.Add(TotalLyapunovEnergy);
        return hash.ToHashCode();
    }

    public static bool operator ==(UnifiedFieldTelemetrySnapshot left, UnifiedFieldTelemetrySnapshot right) => left.Equals(right);
    public static bool operator !=(UnifiedFieldTelemetrySnapshot left, UnifiedFieldTelemetrySnapshot right) => !left.Equals(right);
}

/// <summary>
/// Unmanaged 2D crustal projection cell coupling tectonic seismic strain/waves and
/// fluvial surface runoff/silt to underlying 3D chunk columns (0B GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CrustalProjectionCell
{
    public float ShearStressPa;
    public float WaveAmplitude;
    public float WaveVelocity;
    public float SurfaceWaterDepthMeters;
    public float RunoffMassKg;
    public float SiltLoadKg;
    public float ElevationMeters;
    public float AccumulatedStressImpulseNs;
    public float AccumulatedRunoffFluxKg;
    public float AccumulatedSiltFluxKg;
    public ulong LastImpulseTick;
    public AllostaticPriorityState Priority;
    public uint Flags;

    public static CrustalProjectionCell CreateDefault() => new()
    {
        ShearStressPa = 0.0f,
        WaveAmplitude = 0.0f,
        WaveVelocity = 0.0f,
        SurfaceWaterDepthMeters = 0.0f,
        RunoffMassKg = 0.0f,
        SiltLoadKg = 0.0f,
        ElevationMeters = 0.0f,
        AccumulatedStressImpulseNs = 0.0f,
        AccumulatedRunoffFluxKg = 0.0f,
        AccumulatedSiltFluxKg = 0.0f,
        LastImpulseTick = 0UL,
        Priority = new AllostaticPriorityState
        {
            Priority01 = 1.0f,
            RateDivisor = AllostaticPriority.Divisor60Hz,
            TicksSinceLastPromotion = 0,
            LastEvaluatedTick = 0UL
        },
        Flags = 0U
    };
}

/// <summary>
/// Unmanaged open-addressed sparse crop/mycelium slot keyed by packed 64-bit <c>(x, y, z)</c> coordinate (0B GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SparseCropSlot
{
    public const byte SlotEmpty = 0;
    public const byte SlotOccupied = 1;
    public const byte SlotTombstone = 2;

    public long PackedCoordKey;
    public int WorldX;
    public int WorldY;
    public int WorldZ;
    public float BiomassKg;
    public float GrowthProgress01;
    public float Moisture01;
    public float MycelialCharge01;
    public float AccumulatedTrophicFluxKg;
    public ulong LastStepTick;
    public AllostaticPriorityState Priority;
    public ushort CropKindRaw;
    public byte State;
    public byte Reserved;
}

/// <summary>
/// Unmanaged macro-room trophic/thermal centroid node indexed by <c>RoomId</c> (0B GC).
/// Eliminates string-keyed dictionaries in offscreen foodweb &amp; ecology simulation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RoomCentroidNode
{
    public int RoomId;
    public Vector3 CentroidWorld;
    public float PrimaryProducerBiomassKg;
    public float PrimaryConsumerBiomassKg;
    public float SecondaryConsumerBiomassKg;
    public float DetritusAndCarbonMassKg;
    public float CarryingCapacityKg;
    public float MeanTemperatureKelvin;
    public float MeanMoisture01;
    public float AccumulatedTrophicFluxKg;
    public float AccumulatedThermalFluxJ;
    public AllostaticPriorityState Priority;
    public ulong LastStepTick;
    public byte IsActive;
    public byte BiomeRaw;
    public ushort Flags;

    public readonly float TotalBiomassAndCarbonKg =>
        MathF.Max(0.0f, PrimaryProducerBiomassKg) +
        MathF.Max(0.0f, PrimaryConsumerBiomassKg) +
        MathF.Max(0.0f, SecondaryConsumerBiomassKg) +
        MathF.Max(0.0f, DetritusAndCarbonMassKg) +
        AccumulatedTrophicFluxKg;
}

/// <summary>
/// Unmanaged directed/bidirectional trophic &amp; thermal conductance edge connecting two <see cref="RoomCentroidNode"/> slots (0B GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RoomFluxEdge
{
    public int FromRoomId;
    public int ToRoomId;
    public float Conductance;
    public float PendingTrophicFluxKg;
    public float PendingThermalFluxJ;
    public byte IsActive;
    public byte EdgeKind;
    public ushort Reserved;
}

/// <summary>
/// Unified discrete-tick (<c>60 Hz</c>) multi-physics and trophic potential field solver (<c>M2</c>):
/// <c>Delta Phi = -M(Phi) * grad(mu(Phi)) + H_RUA(a_t)</c>.
/// Enforces exact conservation (<c>C1</c>), explicit-Euler CFL stability and monotone Lyapunov dissipation (<c>C2</c>),
/// and strictly <c>0 B</c> steady-state GC allocation via preallocated contiguous chunk, crustal, crop, and room buffers.
/// Pure C# with zero <c>Godot.*</c> references.
/// </summary>
public sealed class UnifiedPotentialField
{
    public const int ChunkSize = 16;
    public const int CellsPerChunk = ChunkSize * ChunkSize * ChunkSize; // 4096
    public const float CellSpacingMeters = SimulationConstants.VoxelSizeMeters; // 1.0f
    public const int MaxCflSubsteps = 16;
    public const float MaxFaceCourant3D = 0.15f; // Strictly < 0.5 / 3 = 0.16667 for 3D stability
    public const float MaxFaceCourant2D = 0.22f; // Strictly < 0.5 / 2 = 0.25 for 2D stability

    public const int DefaultMaxChunks = 64;
    public const int DefaultCrustalWidthX = 64;
    public const int DefaultCrustalDepthZ = 64;
    public const int DefaultMaxCrops = 2048;
    public const int DefaultMaxRooms = 256;
    public const int DefaultMaxRoomEdges = 1024;

    private const float WaterDensityKgPerM3 = 1000.0f;
    private const float ThermalMobilityScale = 50.0f;
    private const float FluidMobilityScale = 1.0e4f;
    private const float StressDiffusionMobility = 0.08f;
    private const float DefaultRockAcousticImpedance = 1.0e6f;
    private const float TrophicDiffusionMobility = 0.05f;
    private const float MoistureDiffusionMobility = 0.06f;
    private const float MycelialDiffusionMobility = 0.12f;
    private const float SeismicWaveSpeed = 6.0f;
    private const float SeismicOmega0 = 1.5f;
    private const float SeismicDamping = 2.4f;

    // 3D Chunk Hash & Contiguous Storage
    private readonly int _maxChunks;
    private readonly int _chunkHashMask;
    private readonly long[] _chunkKeys;
    private readonly int[] _chunkSlots;
    private readonly ChunkCoord[] _slotCoords;
    private readonly AllostaticPriorityState[] _chunkPriorities;
    private readonly bool[] _chunkShouldStepThisTick;
    private readonly UnifiedCellState[] _cells;
    private readonly UnifiedCellState[] _scratchCells;
    private int _activeChunkCount;

    // 2D Crustal Projection
    private readonly CrustalProjectionCell[] _crustal2D;
    private readonly CrustalProjectionCell[] _crustalScratch;

    // Sparse Crop / Mycelium Open-Addressed Hash
    private readonly int _cropMask;
    private readonly SparseCropSlot[] _cropSlots;
    private int _activeCropCount;

    // Room Centroid Graph
    private readonly int _maxRooms;
    private readonly int _maxRoomEdges;
    private readonly RoomCentroidNode[] _rooms;
    private readonly RoomFluxEdge[] _roomEdges;
    private int _activeRoomCount;
    private int _activeRoomEdgeCount;

    // CausalFluxBus Preallocated Scratch
    private readonly CausalFluxQuantum[] _fluxScratch = new CausalFluxQuantum[CausalFluxBus.Capacity];
    private ulong _lastProcessedFluxTotalCount;

    private UnifiedFieldTelemetrySnapshot _telemetry;

    public int MaxChunks => _maxChunks;
    public int ActiveChunkCount => _activeChunkCount;
    public int CrustalWidthX { get; }
    public int CrustalDepthZ { get; }
    public int ActiveCropCount => _activeCropCount;
    public int ActiveRoomCount => _activeRoomCount;
    public int ActiveRoomEdgeCount => _activeRoomEdgeCount;
    public ulong CurrentMicroTick => _telemetry.MicroTickIndex;

    public UnifiedPotentialField()
        : this(
            DefaultMaxChunks,
            DefaultCrustalWidthX,
            DefaultCrustalDepthZ,
            DefaultMaxCrops,
            DefaultMaxRooms,
            DefaultMaxRoomEdges)
    {
    }

    public UnifiedPotentialField(
        int maxChunks,
        int crustalWidthX,
        int crustalDepthZ,
        int maxCrops,
        int maxRooms,
        int maxRoomEdges)
    {
        if (maxChunks <= 0) throw new ArgumentOutOfRangeException(nameof(maxChunks));
        if (crustalWidthX <= 0) throw new ArgumentOutOfRangeException(nameof(crustalWidthX));
        if (crustalDepthZ <= 0) throw new ArgumentOutOfRangeException(nameof(crustalDepthZ));
        if (maxCrops <= 0) throw new ArgumentOutOfRangeException(nameof(maxCrops));
        if (maxRooms <= 0) throw new ArgumentOutOfRangeException(nameof(maxRooms));
        if (maxRoomEdges <= 0) throw new ArgumentOutOfRangeException(nameof(maxRoomEdges));

        _maxChunks = maxChunks;
        int chunkHashCap = NextPowerOfTwo(Math.Max(16, maxChunks * 2));
        _chunkHashMask = chunkHashCap - 1;
        _chunkKeys = new long[chunkHashCap];
        _chunkSlots = new int[chunkHashCap];
        _slotCoords = new ChunkCoord[maxChunks];
        _chunkPriorities = new AllostaticPriorityState[maxChunks];
        _chunkShouldStepThisTick = new bool[maxChunks];
        _cells = new UnifiedCellState[maxChunks * CellsPerChunk];
        _scratchCells = new UnifiedCellState[maxChunks * CellsPerChunk];

        CrustalWidthX = crustalWidthX;
        CrustalDepthZ = crustalDepthZ;
        _crustal2D = new CrustalProjectionCell[crustalWidthX * crustalDepthZ];
        _crustalScratch = new CrustalProjectionCell[crustalWidthX * crustalDepthZ];

        int cropCap = NextPowerOfTwo(Math.Max(16, maxCrops));
        _cropMask = cropCap - 1;
        _cropSlots = new SparseCropSlot[cropCap];

        _maxRooms = maxRooms;
        _maxRoomEdges = maxRoomEdges;
        _rooms = new RoomCentroidNode[maxRooms];
        _roomEdges = new RoomFluxEdge[maxRoomEdges];

        Clear();
    }

    /// <summary>
    /// Resets all active chunks, crustal cells, sparse crops, room nodes/edges, and telemetry without allocating.
    /// </summary>
    public void Clear()
    {
        Array.Clear(_chunkKeys);
        Array.Fill(_chunkSlots, -1);
        Array.Clear(_slotCoords);
        Array.Clear(_chunkPriorities);
        Array.Clear(_chunkShouldStepThisTick);
        _activeChunkCount = 0;

        for (int i = 0; i < _crustal2D.Length; i++)
        {
            _crustal2D[i] = CrustalProjectionCell.CreateDefault();
        }
        Array.Copy(_crustal2D, _crustalScratch, _crustal2D.Length);

        Array.Clear(_cropSlots);
        _activeCropCount = 0;

        Array.Clear(_rooms);
        Array.Clear(_roomEdges);
        _activeRoomCount = 0;
        _activeRoomEdgeCount = 0;
        _lastProcessedFluxTotalCount = 0UL;

        _telemetry = new UnifiedFieldTelemetrySnapshot
        {
            MicroTickIndex = 0UL,
            ActiveChunkCount = 0,
            CrustalWidthX = CrustalWidthX,
            CrustalDepthZ = CrustalDepthZ,
            ActiveCropCount = 0,
            ActiveRoomCount = 0,
            TotalThermalEnthalpyJ = 0.0f,
            TotalFluidAndSiltMassKg = 0.0f,
            TotalTrophicBiomassKg = 0.0f,
            TotalLyapunovEnergy = 0.0f,
            MaxEffectiveMobility = 0.0f,
            AppliedCflSubstepDt = SimulationConstants.FixedMicroDeltaTime,
            CflSubstepsThisTick = 1
        };
    }

    // -------------------------------------------------------------------------
    // 3D Chunk & Cell Indexing APIs (0B GC)
    // -------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int NextPowerOfTwo(int value)
    {
        int v = 1;
        while (v < value && v < (1 << 29)) v <<= 1;
        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long PackChunkKey(int cx, int cy, int cz)
    {
        const long mask21 = (1L << 21) - 1L;
        long ux = (long)(cx + (1 << 20)) & mask21;
        long uy = (long)(cy + (1 << 20)) & mask21;
        long uz = (long)(cz + (1 << 20)) & mask21;
        return (1L << 63) | (ux << 42) | (uy << 21) | uz;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long PackVoxelKey(int wx, int wy, int wz)
    {
        const long mask21 = (1L << 21) - 1L;
        long ux = (long)(wx + (1 << 20)) & mask21;
        long uy = (long)(wy + (1 << 20)) & mask21;
        long uz = (long)(wz + (1 << 20)) & mask21;
        return (1L << 63) | (ux << 42) | (uy << 21) | uz;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Hash64(long key)
    {
        ulong x = unchecked((ulong)key);
        x ^= x >> 33;
        x *= 0xff51afd7ed558ccdUL;
        x ^= x >> 33;
        x *= 0xc4ceb9fe1a85ec53UL;
        x ^= x >> 33;
        return (int)(x & 0x7fffffffUL);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ComputeLocalCellOffset(int worldX, int worldY, int worldZ)
    {
        return ((worldY & 15) << 8) | ((worldZ & 15) << 4) | (worldX & 15);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ComputeCellIndex(int chunkSlot, int worldX, int worldY, int worldZ)
    {
        return (chunkSlot << 12) | ((worldY & 15) << 8) | ((worldZ & 15) << 4) | (worldX & 15);
    }

    public int EnsureChunkSlot(ChunkCoord coord) => EnsureChunkSlot(coord.X, coord.Y, coord.Z);

    public int EnsureChunkSlot(int chunkX, int chunkY, int chunkZ)
    {
        long key = PackChunkKey(chunkX, chunkY, chunkZ);
        int idx = Hash64(key) & _chunkHashMask;

        for (int probe = 0; probe <= _chunkHashMask; probe++)
        {
            long existingKey = _chunkKeys[idx];
            if (existingKey == key && _chunkSlots[idx] >= 0)
            {
                return _chunkSlots[idx];
            }

            if (existingKey == 0L)
            {
                if (_activeChunkCount >= _maxChunks)
                {
                    return -1;
                }

                int slot = _activeChunkCount++;
                _chunkKeys[idx] = key;
                _chunkSlots[idx] = slot;
                _slotCoords[slot] = new ChunkCoord(chunkX, chunkY, chunkZ);
                _chunkPriorities[slot] = new AllostaticPriorityState
                {
                    Priority01 = 1.0f,
                    RateDivisor = AllostaticPriority.Divisor60Hz,
                    TicksSinceLastPromotion = 0,
                    LastEvaluatedTick = _telemetry.MicroTickIndex
                };

                int baseCell = slot << 12;
                UnifiedCellState def = UnifiedCellState.CreateDefault();
                for (int i = 0; i < CellsPerChunk; i++)
                {
                    _cells[baseCell + i] = def;
                }

                return slot;
            }

            idx = (idx + 1) & _chunkHashMask;
        }

        return -1;
    }

    public bool TryGetChunkSlot(int chunkX, int chunkY, int chunkZ, out int slot)
    {
        long key = PackChunkKey(chunkX, chunkY, chunkZ);
        int idx = Hash64(key) & _chunkHashMask;

        for (int probe = 0; probe <= _chunkHashMask; probe++)
        {
            long existingKey = _chunkKeys[idx];
            if (existingKey == key && _chunkSlots[idx] >= 0)
            {
                slot = _chunkSlots[idx];
                return true;
            }

            if (existingKey == 0L)
            {
                break;
            }

            idx = (idx + 1) & _chunkHashMask;
        }

        slot = -1;
        return false;
    }

    public bool SetChunkPriority(int chunkX, int chunkY, int chunkZ, in AllostaticPriorityState priority)
    {
        if (!TryGetChunkSlot(chunkX, chunkY, chunkZ, out int slot)) return false;
        AllostaticPriorityState normalized = priority;
        normalized.RateDivisor = AllostaticPriority.NormalizeDivisor(priority.RateDivisor);
        normalized.Priority01 = float.IsFinite(priority.Priority01) ? Math.Clamp(priority.Priority01, 0.0f, 1.0f) : 0.0f;
        _chunkPriorities[slot] = normalized;
        return true;
    }

    public bool TryGetChunkPriority(int chunkX, int chunkY, int chunkZ, out AllostaticPriorityState priority)
    {
        if (!TryGetChunkSlot(chunkX, chunkY, chunkZ, out int slot))
        {
            priority = default;
            return false;
        }

        priority = _chunkPriorities[slot];
        return true;
    }

    public bool TryGetCell(int worldX, int worldY, int worldZ, out UnifiedCellState cell)
    {
        int cx = worldX >> 4;
        int cy = worldY >> 4;
        int cz = worldZ >> 4;
        if (!TryGetChunkSlot(cx, cy, cz, out int slot))
        {
            cell = default;
            return false;
        }

        cell = _cells[ComputeCellIndex(slot, worldX, worldY, worldZ)];
        return true;
    }

    public bool SetCell(int worldX, int worldY, int worldZ, in UnifiedCellState cell)
    {
        int slot = EnsureChunkSlot(worldX >> 4, worldY >> 4, worldZ >> 4);
        if (slot < 0) return false;

        UnifiedCellState sanitized = cell;
        sanitized.Flags |= (ushort)UnifiedCellFlags.Active;
        if (!float.IsFinite(sanitized.TemperatureKelvin) || sanitized.TemperatureKelvin < 0.0f)
        {
            sanitized.TemperatureKelvin = UnifiedCellState.DefaultTemperatureKelvin;
        }
        if (!float.IsFinite(sanitized.ThermalEnthalpyJ)) sanitized.ThermalEnthalpyJ = 0.0f;
        if (!float.IsFinite(sanitized.WaterMassKg) || sanitized.WaterMassKg < 0.0f) sanitized.WaterMassKg = 0.0f;
        if (!float.IsFinite(sanitized.HydrostaticHeadMeters) || sanitized.HydrostaticHeadMeters < 0.0f)
        {
            sanitized.HydrostaticHeadMeters = sanitized.WaterMassKg / WaterDensityKgPerM3;
        }
        if (!float.IsFinite(sanitized.SiltMassKg) || sanitized.SiltMassKg < 0.0f) sanitized.SiltMassKg = 0.0f;
        if (!float.IsFinite(sanitized.SteamMassKg) || sanitized.SteamMassKg < 0.0f) sanitized.SteamMassKg = 0.0f;
        if (!float.IsFinite(sanitized.PermeabilityM2) || sanitized.PermeabilityM2 < 0.0f)
        {
            sanitized.PermeabilityM2 = UnifiedCellState.DefaultPermeabilityM2;
        }
        if (!float.IsFinite(sanitized.ThermalConductivityWmk) || sanitized.ThermalConductivityWmk < 0.0f)
        {
            sanitized.ThermalConductivityWmk = UnifiedCellState.DefaultThermalConductivityWmk;
        }

        _cells[ComputeCellIndex(slot, worldX, worldY, worldZ)] = sanitized;
        return true;
    }

    /// <summary>
    /// Atomically commits a conservative voxel mutation into <paramref name="voxelVolume"/> and synchronizes
    /// the corresponding <see cref="UnifiedCellState"/> in <paramref name="unifiedField"/> (when attached) with 0B GC.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool CommitConservativeVoxelSet(
        IVoxelVolume? voxelVolume,
        int worldX,
        int worldY,
        int worldZ,
        in Voxel newVoxel,
        UnifiedPotentialField? unifiedField = null)
    {
        if (voxelVolume == null) return false;
        bool changed = voxelVolume.SetVoxel(worldX, worldY, worldZ, newVoxel);
        if (!changed || unifiedField == null) return changed;

        if (!unifiedField.TryGetCell(worldX, worldY, worldZ, out UnifiedCellState uCell))
        {
            uCell = UnifiedCellState.CreateDefault();
        }

        uCell.MaterialIdRaw = (ushort)newVoxel.Material;
        uCell.Flags |= (ushort)(UnifiedCellFlags.Active | UnifiedCellFlags.InitializedFromVoxel);
        if (newVoxel.IsSolid) uCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

        if (newVoxel.IsFluid)
        {
            uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
            if (newVoxel.FluidVolume > 0)
            {
                uCell.WaterMassKg = newVoxel.FluidSlider * WaterDensityKgPerM3;
                uCell.HydrostaticHeadMeters = newVoxel.FluidSlider;
            }
        }
        else
        {
            uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;
            if (newVoxel.IsAir)
            {
                uCell.WaterMassKg = 0.0f;
                uCell.HydrostaticHeadMeters = 0.0f;
                uCell.ElasticStressPa = 0.0f;
            }
        }

        if (newVoxel.TemperatureK > 0)
        {
            float tempK = newVoxel.TemperatureK;
            float cap = GetCellThermalCapacity(in uCell);
            uCell.TemperatureKelvin = tempK;
            uCell.ThermalEnthalpyJ = (tempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
        }

        unifiedField.SetCell(worldX, worldY, worldZ, in uCell);
        return true;
    }

    /// <summary>
    /// Atomically commits a thermodynamic phase-change voxel transition (e.g. LiquidWater -> SolidIce,
    /// LiquidMagma -> RockObsidian) into <paramref name="voxelVolume"/> and updates <paramref name="unifiedField"/>
    /// conductivity and enthalpy state with 0B steady-state GC.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool CommitConservativeVoxelPhaseChange(
        IVoxelVolume? voxelVolume,
        int worldX,
        int worldY,
        int worldZ,
        in Voxel newVoxel,
        UnifiedPotentialField? unifiedField = null)
    {
        if (!CommitConservativeVoxelSet(voxelVolume, worldX, worldY, worldZ, in newVoxel, unifiedField))
        {
            return false;
        }

        if (unifiedField != null && unifiedField.TryGetCell(worldX, worldY, worldZ, out UnifiedCellState uCell))
        {
            uCell.ThermalConductivityWmk = newVoxel.Material switch
            {
                MaterialId.SolidIce => 2.22f,
                MaterialId.RockObsidian => 1.3f,
                MaterialId.LiquidWater => 0.6f,
                MaterialId.LiquidMagma => 2.5f,
                _ => uCell.ThermalConductivityWmk
            };
            unifiedField.SetCell(worldX, worldY, worldZ, in uCell);
        }

        return true;
    }

    // -------------------------------------------------------------------------
    // Cluster 1-4 Direct & Accumulated Flux Adapters (0B GC)
    // -------------------------------------------------------------------------

    public bool AddThermalEnthalpy(int worldX, int worldY, int worldZ, float deltaEnthalpyJ)
    {
        if (!float.IsFinite(deltaEnthalpyJ)) return false;
        int slot = EnsureChunkSlot(worldX >> 4, worldY >> 4, worldZ >> 4);
        if (slot < 0) return false;

        int cellIdx = ComputeCellIndex(slot, worldX, worldY, worldZ);
        ref UnifiedCellState c = ref _cells[cellIdx];
        c.ThermalEnthalpyJ += deltaEnthalpyJ;
        float cap = GetCellThermalCapacity(in c);
        c.TemperatureKelvin = MathF.Max(0.0f, c.TemperatureKelvin + (deltaEnthalpyJ / cap));
        return true;
    }

    public bool AddFluidMass(
        int worldX,
        int worldY,
        int worldZ,
        float deltaWaterKg,
        float deltaSiltKg = 0.0f,
        float deltaSteamKg = 0.0f)
    {
        if (!float.IsFinite(deltaWaterKg) || !float.IsFinite(deltaSiltKg) || !float.IsFinite(deltaSteamKg))
        {
            return false;
        }

        int slot = EnsureChunkSlot(worldX >> 4, worldY >> 4, worldZ >> 4);
        if (slot < 0) return false;

        int cellIdx = ComputeCellIndex(slot, worldX, worldY, worldZ);
        ref UnifiedCellState c = ref _cells[cellIdx];
        c.WaterMassKg = MathF.Max(0.0f, c.WaterMassKg + deltaWaterKg);
        c.SiltMassKg = MathF.Max(0.0f, c.SiltMassKg + deltaSiltKg);
        c.SteamMassKg = MathF.Max(0.0f, c.SteamMassKg + deltaSteamKg);
        c.HydrostaticHeadMeters = c.WaterMassKg / WaterDensityKgPerM3;

        float totalMass = c.WaterMassKg + c.SiltMassKg;
        c.SlurryPackingFraction = totalMass > 1e-4f
            ? Math.Clamp(c.SiltMassKg / (totalMass + 1e-4f), 0.0f, UnifiedCellState.MaxSlurryPackingFraction)
            : 0.0f;

        if (c.WaterMassKg > 1e-3f)
        {
            c.Flags |= (ushort)UnifiedCellFlags.Fluid;
            if (c.WaterMassKg >= 999.0f) c.Flags |= (ushort)UnifiedCellFlags.Saturated;
        }

        return true;
    }

    public bool AddElasticStress(
        int worldX,
        int worldY,
        int worldZ,
        float deltaStressPa,
        float deltaFractureDamage01 = 0.0f,
        float deltaWaveImpulse = 0.0f)
    {
        if (!float.IsFinite(deltaStressPa) || !float.IsFinite(deltaFractureDamage01) || !float.IsFinite(deltaWaveImpulse))
        {
            return false;
        }

        int slot = EnsureChunkSlot(worldX >> 4, worldY >> 4, worldZ >> 4);
        if (slot < 0) return false;

        int cellIdx = ComputeCellIndex(slot, worldX, worldY, worldZ);
        ref UnifiedCellState c = ref _cells[cellIdx];
        c.ElasticStressPa += deltaStressPa;
        c.FractureDamage01 = Math.Clamp(c.FractureDamage01 + deltaFractureDamage01, 0.0f, 1.0f);
        c.SeismicWaveVelocity += deltaWaveImpulse;
        if (c.FractureDamage01 >= 0.99f)
        {
            c.Flags |= (ushort)UnifiedCellFlags.Fractured;
        }

        return true;
    }

    public bool AddTrophicBiomass(
        int worldX,
        int worldY,
        int worldZ,
        float deltaCarbonMassKg,
        float deltaMoisture01 = 0.0f,
        float deltaMycelialCharge01 = 0.0f)
    {
        if (!float.IsFinite(deltaCarbonMassKg) || !float.IsFinite(deltaMoisture01) || !float.IsFinite(deltaMycelialCharge01))
        {
            return false;
        }

        int slot = EnsureChunkSlot(worldX >> 4, worldY >> 4, worldZ >> 4);
        if (slot < 0) return false;

        int cellIdx = ComputeCellIndex(slot, worldX, worldY, worldZ);
        ref UnifiedCellState c = ref _cells[cellIdx];
        c.NutrientCarbonMassKg = MathF.Max(0.0f, c.NutrientCarbonMassKg + deltaCarbonMassKg);
        c.SubstrateMoisture01 = Math.Clamp(c.SubstrateMoisture01 + deltaMoisture01, 0.0f, 1.0f);
        c.MycelialCharge01 = Math.Clamp(c.MycelialCharge01 + deltaMycelialCharge01, 0.0f, 1.0f);
        if (c.MycelialCharge01 > 0.0f)
        {
            c.Flags |= (ushort)UnifiedCellFlags.MycelialNode;
        }

        return true;
    }

    // -------------------------------------------------------------------------
    // Conservative Voxel Commit & Unified Moisture Sampling Helpers (0B GC)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Conservatively commits a voxel state change to <paramref name="volume"/> only if different,
    /// and synchronizes any loaded <see cref="UnifiedPotentialField"/> cell state (0B GC).
    /// </summary>
    public static bool CommitVoxelConservative(
        IVoxelVolume? volume,
        int x,
        int y,
        int z,
        in Voxel nextVoxel,
        UnifiedPotentialField? field = null,
        int fieldOffsetX = 0,
        int fieldOffsetY = 0,
        int fieldOffsetZ = 0)
    {
        if (volume == null) return false;

        Voxel current = volume.GetVoxel(x, y, z);
        if (current == nextVoxel) return false;

        bool committed = volume.SetVoxel(x, y, z, in nextVoxel);
        if (committed && field != null)
        {
            SyncCommittedVoxelToField(field, x + fieldOffsetX, y + fieldOffsetY, z + fieldOffsetZ, in nextVoxel);
        }
        return committed;
    }

    /// <summary>
    /// Conservatively commits a voxel state change to <paramref name="volume"/> only if different,
    /// and synchronizes any loaded <see cref="UnifiedPotentialField"/> cell state (0B GC).
    /// </summary>
    public static bool CommitVoxelConservative(
        IContinuousVoxelVolume? volume,
        int x,
        int y,
        int z,
        in Voxel nextVoxel,
        UnifiedPotentialField? field = null,
        int fieldOffsetX = 0,
        int fieldOffsetY = 0,
        int fieldOffsetZ = 0)
    {
        if (volume == null) return false;

        Voxel current = volume.GetVoxel(x, y, z);
        if (current == nextVoxel) return false;

        volume.SetVoxel(x, y, z, nextVoxel);
        if (field != null)
        {
            SyncCommittedVoxelToField(field, x + fieldOffsetX, y + fieldOffsetY, z + fieldOffsetZ, in nextVoxel);
        }
        return true;
    }

    private static void SyncCommittedVoxelToField(
        UnifiedPotentialField field,
        int wx,
        int wy,
        int wz,
        in Voxel voxel)
    {
        if (!field.TryGetCell(wx, wy, wz, out UnifiedCellState uCell))
        {
            return;
        }

        uCell.MaterialIdRaw = (ushort)voxel.Material;
        ushort flags = (ushort)(uCell.Flags | (ushort)UnifiedCellFlags.Active);
        if (voxel.IsSolid) flags |= (ushort)UnifiedCellFlags.Solid;
        else flags &= (ushort)~UnifiedCellFlags.Solid;

        if (voxel.IsFluid) flags |= (ushort)UnifiedCellFlags.Fluid;
        else flags &= (ushort)~UnifiedCellFlags.Fluid;

        uCell.Flags = flags;
        if (voxel.IsSolid)
        {
            float siltKg = voxel.CustomData.MudSiltLevel * 25.0f;
            if (siltKg > uCell.SiltMassKg)
            {
                uCell.SiltMassKg = siltKg;
            }
            if (voxel.Sliders.MoistureSlider > uCell.SubstrateMoisture01)
            {
                uCell.SubstrateMoisture01 = Math.Clamp(voxel.Sliders.MoistureSlider, 0.0f, 1.0f);
            }
        }
        else if (voxel.IsFluid)
        {
            uCell.WaterMassKg = voxel.FluidSlider * WaterDensityKgPerM3;
            uCell.HydrostaticHeadMeters = voxel.FluidSlider;
        }
        else
        {
            uCell.WaterMassKg = 0.0f;
            uCell.HydrostaticHeadMeters = 0.0f;
        }

        field.SetCell(wx, wy, wz, in uCell);
    }

    /// <summary>
    /// Samples local substrate moisture from this <see cref="UnifiedPotentialField"/> and optional fallback
    /// <see cref="IVoxelVolume"/> neighborhood with 0B steady-state GC.
    /// </summary>
    public float SampleUnifiedCellMoisture(Vector3 worldPos, IVoxelVolume? fallbackVolume = null) =>
        SampleUnifiedCellMoisture(this, fallbackVolume, worldPos, out _, out _, out _);

    /// <summary>
    /// Samples local substrate moisture and mycelial bio-electric charge from <paramref name="field"/>
    /// and/or <paramref name="volume"/> around <paramref name="worldPos"/> with 0B steady-state GC.
    /// </summary>
    public static float SampleUnifiedCellMoisture(
        UnifiedPotentialField? field,
        IVoxelVolume? volume,
        Vector3 worldPos,
        out float fieldMycelialCharge,
        out bool hasFieldCell,
        out bool hasSample)
    {
        int cx = (int)MathF.Floor(worldPos.X);
        int cy = (int)MathF.Floor(worldPos.Y);
        int cz = (int)MathF.Floor(worldPos.Z);

        bool hasVoxelMoisture = false;
        float voxelMoisture = 0.0f;
        if (volume != null)
        {
            hasVoxelMoisture = true;
            float weightedSum = 0.0f;
            float totalWeight = 0.0f;

            for (int dy = -1; dy <= 0; dy++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        Voxel v = volume.GetVoxel(cx + dx, cy + dy, cz + dz);
                        if (v.Material == MaterialId.None) continue;

                        if (v.Material == MaterialId.LiquidWater || v.IsFluid)
                        {
                            float waterFactor = Math.Max(0.80f, v.FluidSlider);
                            weightedSum += waterFactor * 2.0f;
                            totalWeight += 2.0f;
                        }
                        else if (MaterialRegistry.GetCategory(v.Material) == MaterialCategory.Soil)
                        {
                            float soilMoisture = Math.Clamp(
                                Math.Max(0.22f, v.Sliders.MoistureSlider) + (v.Sliders.MudSiltLevel / 3.0f) * 0.18f,
                                0.15f,
                                1.0f);
                            weightedSum += soilMoisture * 1.5f;
                            totalWeight += 1.5f;
                        }
                        else if (v.IsSolid)
                        {
                            float rockMoisture = Math.Clamp(0.10f + v.Sliders.MoistureSlider * 0.55f, 0.08f, 0.65f);
                            weightedSum += rockMoisture * 0.5f;
                            totalWeight += 0.5f;
                        }
                    }
                }
            }

            voxelMoisture = totalWeight <= 1e-4f
                ? 0.20f
                : Math.Clamp(weightedSum / totalWeight, 0.05f, 1.0f);
        }

        hasFieldCell = false;
        float fieldMoisture = 0.0f;
        fieldMycelialCharge = 0.0f;
        if (field != null)
        {
            if (field.TryGetCell(cx, cy, cz, out UnifiedCellState cellHere))
            {
                hasFieldCell = true;
                fieldMoisture = cellHere.SubstrateMoisture01;
                fieldMycelialCharge = cellHere.MycelialCharge01;
            }
            if (field.TryGetCell(cx, cy - 1, cz, out UnifiedCellState cellBelow))
            {
                hasFieldCell = true;
                if (cellBelow.SubstrateMoisture01 > fieldMoisture)
                {
                    fieldMoisture = cellBelow.SubstrateMoisture01;
                }
                if (cellBelow.MycelialCharge01 > fieldMycelialCharge)
                {
                    fieldMycelialCharge = cellBelow.MycelialCharge01;
                }
            }
        }

        if (hasFieldCell && (!hasVoxelMoisture || fieldMoisture > 0.0f))
        {
            hasSample = true;
            return hasVoxelMoisture
                ? MathF.Max(voxelMoisture, Math.Clamp(fieldMoisture, 0.05f, 1.0f))
                : Math.Clamp(fieldMoisture, 0.05f, 1.0f);
        }

        if (hasVoxelMoisture)
        {
            hasSample = true;
            return voxelMoisture;
        }

        hasSample = false;
        return 0.0f;
    }

    public bool AccumulateThermalFlux(int worldX, int worldY, int worldZ, float fluxJ)
    {
        if (!float.IsFinite(fluxJ)) return false;
        int slot = EnsureChunkSlot(worldX >> 4, worldY >> 4, worldZ >> 4);
        if (slot < 0) return false;

        _cells[ComputeCellIndex(slot, worldX, worldY, worldZ)].AccumulatedThermalFluxJ += fluxJ;
        return true;
    }

    public bool AccumulateFluidFlux(int worldX, int worldY, int worldZ, float fluxKg)
    {
        if (!float.IsFinite(fluxKg)) return false;
        int slot = EnsureChunkSlot(worldX >> 4, worldY >> 4, worldZ >> 4);
        if (slot < 0) return false;

        _cells[ComputeCellIndex(slot, worldX, worldY, worldZ)].AccumulatedFluidFluxKg += fluxKg;
        return true;
    }

    public bool AccumulateStressImpulse(int worldX, int worldY, int worldZ, float impulseNs)
    {
        if (!float.IsFinite(impulseNs)) return false;
        int slot = EnsureChunkSlot(worldX >> 4, worldY >> 4, worldZ >> 4);
        if (slot < 0) return false;

        _cells[ComputeCellIndex(slot, worldX, worldY, worldZ)].AccumulatedStressImpulseNs += impulseNs;
        return true;
    }

    public bool AccumulateTrophicFlux(int worldX, int worldY, int worldZ, float fluxKg)
    {
        if (!float.IsFinite(fluxKg)) return false;
        int slot = EnsureChunkSlot(worldX >> 4, worldY >> 4, worldZ >> 4);
        if (slot < 0) return false;

        _cells[ComputeCellIndex(slot, worldX, worldY, worldZ)].AccumulatedTrophicFluxKg += fluxKg;
        return true;
    }

    // -------------------------------------------------------------------------
    // 2D Crustal Projection APIs (0B GC)
    // -------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsInCrustalBounds(int x, int z) =>
        (uint)x < (uint)CrustalWidthX && (uint)z < (uint)CrustalDepthZ;

    public bool TryGetCrustalCell(int x, int z, out CrustalProjectionCell cell)
    {
        if (!IsInCrustalBounds(x, z))
        {
            cell = default;
            return false;
        }

        cell = _crustal2D[z * CrustalWidthX + x];
        return true;
    }

    public bool SetCrustalCell(int x, int z, in CrustalProjectionCell cell)
    {
        if (!IsInCrustalBounds(x, z)) return false;
        _crustal2D[z * CrustalWidthX + x] = cell;
        return true;
    }

    public bool AddCrustalImpulse(
        int x,
        int z,
        float deltaShearStressPa,
        float deltaWaveVelocity = 0.0f,
        float deltaRunoffKg = 0.0f,
        float deltaSiltKg = 0.0f)
    {
        if (!IsInCrustalBounds(x, z)) return false;
        if (!float.IsFinite(deltaShearStressPa) ||
            !float.IsFinite(deltaWaveVelocity) ||
            !float.IsFinite(deltaRunoffKg) ||
            !float.IsFinite(deltaSiltKg))
        {
            return false;
        }

        ref CrustalProjectionCell cell = ref _crustal2D[z * CrustalWidthX + x];
        cell.ShearStressPa += deltaShearStressPa;
        cell.WaveVelocity += deltaWaveVelocity;
        cell.RunoffMassKg = MathF.Max(0.0f, cell.RunoffMassKg + deltaRunoffKg);
        cell.SurfaceWaterDepthMeters = cell.RunoffMassKg / WaterDensityKgPerM3;
        cell.SiltLoadKg = MathF.Max(0.0f, cell.SiltLoadKg + deltaSiltKg);
        cell.LastImpulseTick = _telemetry.MicroTickIndex;
        return true;
    }

    public void StepCrustal2D(ulong microTickIndex) =>
        StepCrustal2D(microTickIndex, SimulationConstants.FixedMicroDeltaTime);

    public void StepCrustal2D(ulong microTickIndex, float dt)
    {
        if (!float.IsFinite(dt) || dt <= 0.0f) return;

        int total = _crustal2D.Length;
        Array.Copy(_crustal2D, _crustalScratch, total);

        // Flush accumulators on active crustal cells
        for (int i = 0; i < total; i++)
        {
            ref CrustalProjectionCell c = ref _crustal2D[i];
            if (!c.Priority.ShouldStepThisTick(microTickIndex)) continue;

            if (c.AccumulatedStressImpulseNs != 0.0f)
            {
                c.ShearStressPa += c.AccumulatedStressImpulseNs;
                c.AccumulatedStressImpulseNs = 0.0f;
            }
            if (c.AccumulatedRunoffFluxKg != 0.0f)
            {
                c.RunoffMassKg = MathF.Max(0.0f, c.RunoffMassKg + c.AccumulatedRunoffFluxKg);
                c.SurfaceWaterDepthMeters = c.RunoffMassKg / WaterDensityKgPerM3;
                c.AccumulatedRunoffFluxKg = 0.0f;
            }
            if (c.AccumulatedSiltFluxKg != 0.0f)
            {
                c.SiltLoadKg = MathF.Max(0.0f, c.SiltLoadKg + c.AccumulatedSiltFluxKg);
                c.AccumulatedSiltFluxKg = 0.0f;
            }
            _crustalScratch[i] = c;
        }

        float invDxSq = 1.0f / (CellSpacingMeters * CellSpacingMeters);
        float cSq = SeismicWaveSpeed * SeismicWaveSpeed * invDxSq;
        float runoffAlpha = MathF.Min(0.18f * dt * invDxSq, MaxFaceCourant2D);
        float stressAlpha = MathF.Min(StressDiffusionMobility * dt * invDxSq, MaxFaceCourant2D);
        float waveDampInv = 1.0f / (1.0f + SeismicDamping * dt);

        int w = CrustalWidthX;
        int d = CrustalDepthZ;

        for (int z = 0; z < d; z++)
        {
            int row = z * w;
            for (int x = 0; x < w; x++)
            {
                int idx = row + x;
                ref readonly CrustalProjectionCell cur = ref _crustal2D[idx];
                bool curSteps = cur.Priority.ShouldStepThisTick(microTickIndex);

                // Conservative +X face exchange
                if (x + 1 < w)
                {
                    int rightIdx = idx + 1;
                    ref readonly CrustalProjectionCell right = ref _crustal2D[rightIdx];
                    bool rightSteps = right.Priority.ShouldStepThisTick(microTickIndex);

                    if (curSteps || rightSteps)
                    {
                        float stressFlux = stressAlpha * (cur.ShearStressPa - right.ShearStressPa);
                        float runoffFlux = ClampConservativeMassFlux(
                            runoffAlpha * (cur.RunoffMassKg - right.RunoffMassKg),
                            cur.RunoffMassKg,
                            right.RunoffMassKg,
                            0.25f);
                        float siltFlux = ClampConservativeMassFlux(
                            runoffAlpha * 0.5f * (cur.SiltLoadKg - right.SiltLoadKg),
                            cur.SiltLoadKg,
                            right.SiltLoadKg,
                            0.25f);

                        ApplyCrustalFaceFlux(idx, rightIdx, curSteps, rightSteps, stressFlux, runoffFlux, siltFlux);
                    }
                }

                // Conservative +Z face exchange
                if (z + 1 < d)
                {
                    int fwdIdx = idx + w;
                    ref readonly CrustalProjectionCell fwd = ref _crustal2D[fwdIdx];
                    bool fwdSteps = fwd.Priority.ShouldStepThisTick(microTickIndex);

                    if (curSteps || fwdSteps)
                    {
                        float stressFlux = stressAlpha * (cur.ShearStressPa - fwd.ShearStressPa);
                        float runoffFlux = ClampConservativeMassFlux(
                            runoffAlpha * (cur.RunoffMassKg - fwd.RunoffMassKg),
                            cur.RunoffMassKg,
                            fwd.RunoffMassKg,
                            0.25f);
                        float siltFlux = ClampConservativeMassFlux(
                            runoffAlpha * 0.5f * (cur.SiltLoadKg - fwd.SiltLoadKg),
                            cur.SiltLoadKg,
                            fwd.SiltLoadKg,
                            0.25f);

                        ApplyCrustalFaceFlux(idx, fwdIdx, curSteps, fwdSteps, stressFlux, runoffFlux, siltFlux);
                    }
                }

                if (curSteps && (cur.WaveAmplitude != 0.0f || cur.WaveVelocity != 0.0f))
                {
                    float aL = x > 0 ? _crustal2D[idx - 1].WaveAmplitude : cur.WaveAmplitude;
                    float aR = x + 1 < w ? _crustal2D[idx + 1].WaveAmplitude : cur.WaveAmplitude;
                    float aB = z > 0 ? _crustal2D[idx - w].WaveAmplitude : cur.WaveAmplitude;
                    float aF = z + 1 < d ? _crustal2D[idx + w].WaveAmplitude : cur.WaveAmplitude;

                    float lapA = (aL + aR + aB + aF) - 4.0f * cur.WaveAmplitude;
                    float accel = cSq * lapA - (SeismicOmega0 * SeismicOmega0 * cur.WaveAmplitude);
                    float nextVel = (cur.WaveVelocity + dt * accel) * waveDampInv;
                    float nextAmp = cur.WaveAmplitude + dt * nextVel;

                    _crustalScratch[idx].WaveVelocity = MathF.Abs(nextVel) < 1e-7f ? 0.0f : nextVel;
                    _crustalScratch[idx].WaveAmplitude = MathF.Abs(nextAmp) < 1e-7f ? 0.0f : nextAmp;
                }
            }
        }

        Array.Copy(_crustalScratch, _crustal2D, total);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyCrustalFaceFlux(
        int idxA,
        int idxB,
        bool stepA,
        bool stepB,
        float stressFlux,
        float runoffFlux,
        float siltFlux)
    {
        if (stepA)
        {
            _crustalScratch[idxA].ShearStressPa -= stressFlux;
            _crustalScratch[idxA].RunoffMassKg = MathF.Max(0.0f, _crustalScratch[idxA].RunoffMassKg - runoffFlux);
            _crustalScratch[idxA].SurfaceWaterDepthMeters = _crustalScratch[idxA].RunoffMassKg / WaterDensityKgPerM3;
            _crustalScratch[idxA].SiltLoadKg = MathF.Max(0.0f, _crustalScratch[idxA].SiltLoadKg - siltFlux);
        }
        else
        {
            _crustalScratch[idxA].AccumulatedStressImpulseNs -= stressFlux;
            _crustalScratch[idxA].AccumulatedRunoffFluxKg -= runoffFlux;
            _crustalScratch[idxA].AccumulatedSiltFluxKg -= siltFlux;
        }

        if (stepB)
        {
            _crustalScratch[idxB].ShearStressPa += stressFlux;
            _crustalScratch[idxB].RunoffMassKg = MathF.Max(0.0f, _crustalScratch[idxB].RunoffMassKg + runoffFlux);
            _crustalScratch[idxB].SurfaceWaterDepthMeters = _crustalScratch[idxB].RunoffMassKg / WaterDensityKgPerM3;
            _crustalScratch[idxB].SiltLoadKg = MathF.Max(0.0f, _crustalScratch[idxB].SiltLoadKg + siltFlux);
        }
        else
        {
            _crustalScratch[idxB].AccumulatedStressImpulseNs += stressFlux;
            _crustalScratch[idxB].AccumulatedRunoffFluxKg += runoffFlux;
            _crustalScratch[idxB].AccumulatedSiltFluxKg += siltFlux;
        }
    }

    // -------------------------------------------------------------------------
    // Sparse Crop / Mycelium Open-Addressed Hash APIs (0B GC)
    // -------------------------------------------------------------------------

    public int EnsureCropSlot(int worldX, int worldY, int worldZ, ushort cropKindRaw = 0)
    {
        long key = PackVoxelKey(worldX, worldY, worldZ);
        int idx = Hash64(key) & _cropMask;
        int firstTombstone = -1;

        for (int probe = 0; probe <= _cropMask; probe++)
        {
            ref SparseCropSlot slot = ref _cropSlots[idx];
            if (slot.State == SparseCropSlot.SlotOccupied && slot.PackedCoordKey == key)
            {
                return idx;
            }
            if (slot.State == SparseCropSlot.SlotTombstone && firstTombstone < 0)
            {
                firstTombstone = idx;
            }
            if (slot.State == SparseCropSlot.SlotEmpty)
            {
                int target = firstTombstone >= 0 ? firstTombstone : idx;
                _cropSlots[target] = new SparseCropSlot
                {
                    PackedCoordKey = key,
                    WorldX = worldX,
                    WorldY = worldY,
                    WorldZ = worldZ,
                    BiomassKg = 0.0f,
                    GrowthProgress01 = 0.0f,
                    Moisture01 = 0.0f,
                    MycelialCharge01 = 0.0f,
                    AccumulatedTrophicFluxKg = 0.0f,
                    LastStepTick = _telemetry.MicroTickIndex,
                    Priority = new AllostaticPriorityState
                    {
                        Priority01 = 1.0f,
                        RateDivisor = AllostaticPriority.Divisor60Hz,
                        TicksSinceLastPromotion = 0,
                        LastEvaluatedTick = _telemetry.MicroTickIndex
                    },
                    CropKindRaw = cropKindRaw,
                    State = SparseCropSlot.SlotOccupied,
                    Reserved = 0
                };
                _activeCropCount++;
                return target;
            }

            idx = (idx + 1) & _cropMask;
        }

        return -1;
    }

    public bool TryGetCropSlot(int worldX, int worldY, int worldZ, out SparseCropSlot crop)
    {
        long key = PackVoxelKey(worldX, worldY, worldZ);
        int idx = Hash64(key) & _cropMask;

        for (int probe = 0; probe <= _cropMask; probe++)
        {
            ref readonly SparseCropSlot slot = ref _cropSlots[idx];
            if (slot.State == SparseCropSlot.SlotOccupied && slot.PackedCoordKey == key)
            {
                crop = slot;
                return true;
            }
            if (slot.State == SparseCropSlot.SlotEmpty)
            {
                break;
            }
            idx = (idx + 1) & _cropMask;
        }

        crop = default;
        return false;
    }

    public bool SetCropSlot(int worldX, int worldY, int worldZ, in SparseCropSlot crop)
    {
        int idx = EnsureCropSlot(worldX, worldY, worldZ, crop.CropKindRaw);
        if (idx < 0) return false;

        SparseCropSlot sanitized = crop;
        sanitized.PackedCoordKey = PackVoxelKey(worldX, worldY, worldZ);
        sanitized.WorldX = worldX;
        sanitized.WorldY = worldY;
        sanitized.WorldZ = worldZ;
        sanitized.State = SparseCropSlot.SlotOccupied;
        sanitized.BiomassKg = float.IsFinite(crop.BiomassKg) ? MathF.Max(0.0f, crop.BiomassKg) : 0.0f;
        sanitized.GrowthProgress01 = float.IsFinite(crop.GrowthProgress01) ? Math.Clamp(crop.GrowthProgress01, 0.0f, 1.0f) : 0.0f;
        sanitized.Moisture01 = float.IsFinite(crop.Moisture01) ? Math.Clamp(crop.Moisture01, 0.0f, 1.0f) : 0.0f;
        sanitized.MycelialCharge01 = float.IsFinite(crop.MycelialCharge01) ? Math.Clamp(crop.MycelialCharge01, 0.0f, 1.0f) : 0.0f;
        _cropSlots[idx] = sanitized;
        return true;
    }

    public bool RemoveCropSlot(int worldX, int worldY, int worldZ)
    {
        long key = PackVoxelKey(worldX, worldY, worldZ);
        int idx = Hash64(key) & _cropMask;

        for (int probe = 0; probe <= _cropMask; probe++)
        {
            ref SparseCropSlot slot = ref _cropSlots[idx];
            if (slot.State == SparseCropSlot.SlotOccupied && slot.PackedCoordKey == key)
            {
                slot = default;
                slot.State = SparseCropSlot.SlotTombstone;
                if (_activeCropCount > 0) _activeCropCount--;
                return true;
            }
            if (slot.State == SparseCropSlot.SlotEmpty)
            {
                break;
            }
            idx = (idx + 1) & _cropMask;
        }

        return false;
    }

    public void StepCropSlot(int slotIndex, ulong microTickIndex, float dt)
    {
        if ((uint)slotIndex >= (uint)_cropSlots.Length) return;
        if (!float.IsFinite(dt) || dt <= 0.0f) return;

        ref SparseCropSlot crop = ref _cropSlots[slotIndex];
        if (crop.State != SparseCropSlot.SlotOccupied) return;
        if (!crop.Priority.ShouldStepThisTick(microTickIndex)) return;

        if (crop.AccumulatedTrophicFluxKg != 0.0f)
        {
            crop.BiomassKg = MathF.Max(0.0f, crop.BiomassKg + crop.AccumulatedTrophicFluxKg);
            crop.AccumulatedTrophicFluxKg = 0.0f;
        }

        // Couple moisture & mycelial bio-electric charge conservatively with underlying 3D soil cell if loaded
        if (TryGetChunkSlot(crop.WorldX >> 4, crop.WorldY >> 4, crop.WorldZ >> 4, out int chunkSlot))
        {
            int cellIdx = ComputeCellIndex(chunkSlot, crop.WorldX, crop.WorldY, crop.WorldZ);
            ref UnifiedCellState cell = ref _cells[cellIdx];

            float moistureExchange = Math.Clamp(0.10f * dt, 0.0f, 0.25f) * (cell.SubstrateMoisture01 - crop.Moisture01);
            crop.Moisture01 = Math.Clamp(crop.Moisture01 + moistureExchange, 0.0f, 1.0f);
            cell.SubstrateMoisture01 = Math.Clamp(cell.SubstrateMoisture01 - moistureExchange, 0.0f, 1.0f);

            // Conservative carbon assimilation from local soil carbon pool when moisture permits
            float uptakeRate = 0.05f * crop.Moisture01 * dt;
            float maxTransfer = Math.Clamp(uptakeRate * cell.NutrientCarbonMassKg, 0.0f, cell.NutrientCarbonMassKg * 0.25f);
            if (maxTransfer > 0.0f)
            {
                cell.NutrientCarbonMassKg -= maxTransfer;
                crop.BiomassKg += maxTransfer;
                crop.GrowthProgress01 = Math.Clamp(crop.GrowthProgress01 + maxTransfer * 0.1f, 0.0f, 1.0f);
            }

            float chargeExchange = Math.Clamp(0.15f * dt, 0.0f, 0.25f) * (cell.MycelialCharge01 - crop.MycelialCharge01);
            crop.MycelialCharge01 = Math.Clamp(crop.MycelialCharge01 + chargeExchange, 0.0f, 1.0f);
            cell.MycelialCharge01 = Math.Clamp(cell.MycelialCharge01 - chargeExchange, 0.0f, 1.0f);
        }

        crop.LastStepTick = microTickIndex;
    }

    // -------------------------------------------------------------------------
    // Room Centroid Graph APIs (0B GC)
    // -------------------------------------------------------------------------

    private int FindRoomIndex(int roomId)
    {
        for (int i = 0; i < _activeRoomCount; i++)
        {
            if (_rooms[i].IsActive != 0 && _rooms[i].RoomId == roomId)
            {
                return i;
            }
        }
        return -1;
    }

    public int EnsureRoomNode(int roomId, Vector3 centroidWorld, float carryingCapacityKg = 100.0f, byte biomeRaw = 0)
    {
        int existing = FindRoomIndex(roomId);
        if (existing >= 0) return existing;
        if (_activeRoomCount >= _maxRooms) return -1;

        int idx = _activeRoomCount++;
        _rooms[idx] = new RoomCentroidNode
        {
            RoomId = roomId,
            CentroidWorld = centroidWorld,
            PrimaryProducerBiomassKg = 0.0f,
            PrimaryConsumerBiomassKg = 0.0f,
            SecondaryConsumerBiomassKg = 0.0f,
            DetritusAndCarbonMassKg = 0.0f,
            CarryingCapacityKg = MathF.Max(0.01f, carryingCapacityKg),
            MeanTemperatureKelvin = UnifiedCellState.DefaultTemperatureKelvin,
            MeanMoisture01 = 0.5f,
            AccumulatedTrophicFluxKg = 0.0f,
            AccumulatedThermalFluxJ = 0.0f,
            Priority = new AllostaticPriorityState
            {
                Priority01 = 1.0f,
                RateDivisor = AllostaticPriority.Divisor60Hz,
                TicksSinceLastPromotion = 0,
                LastEvaluatedTick = _telemetry.MicroTickIndex
            },
            LastStepTick = _telemetry.MicroTickIndex,
            IsActive = 1,
            BiomeRaw = biomeRaw,
            Flags = 0
        };
        return idx;
    }

    public bool TryGetRoomNode(int roomId, out RoomCentroidNode room)
    {
        int idx = FindRoomIndex(roomId);
        if (idx < 0)
        {
            room = default;
            return false;
        }
        room = _rooms[idx];
        return true;
    }

    public bool SetRoomNode(int roomId, in RoomCentroidNode room)
    {
        int idx = EnsureRoomNode(roomId, room.CentroidWorld, room.CarryingCapacityKg, room.BiomeRaw);
        if (idx < 0) return false;

        RoomCentroidNode sanitized = room;
        sanitized.RoomId = roomId;
        sanitized.IsActive = 1;
        sanitized.CarryingCapacityKg = float.IsFinite(room.CarryingCapacityKg) ? MathF.Max(0.01f, room.CarryingCapacityKg) : 100.0f;
        sanitized.PrimaryProducerBiomassKg = float.IsFinite(room.PrimaryProducerBiomassKg) ? MathF.Max(0.0f, room.PrimaryProducerBiomassKg) : 0.0f;
        sanitized.PrimaryConsumerBiomassKg = float.IsFinite(room.PrimaryConsumerBiomassKg) ? MathF.Max(0.0f, room.PrimaryConsumerBiomassKg) : 0.0f;
        sanitized.SecondaryConsumerBiomassKg = float.IsFinite(room.SecondaryConsumerBiomassKg) ? MathF.Max(0.0f, room.SecondaryConsumerBiomassKg) : 0.0f;
        sanitized.DetritusAndCarbonMassKg = float.IsFinite(room.DetritusAndCarbonMassKg) ? MathF.Max(0.0f, room.DetritusAndCarbonMassKg) : 0.0f;
        sanitized.MeanTemperatureKelvin = float.IsFinite(room.MeanTemperatureKelvin) ? MathF.Max(0.0f, room.MeanTemperatureKelvin) : UnifiedCellState.DefaultTemperatureKelvin;
        sanitized.MeanMoisture01 = float.IsFinite(room.MeanMoisture01) ? Math.Clamp(room.MeanMoisture01, 0.0f, 1.0f) : 0.5f;
        _rooms[idx] = sanitized;
        return true;
    }

    public int EnsureRoomEdge(int fromRoomId, int toRoomId, float conductance = 0.1f, byte edgeKind = 0)
    {
        if (fromRoomId == toRoomId) return -1;
        for (int i = 0; i < _activeRoomEdgeCount; i++)
        {
            ref RoomFluxEdge e = ref _roomEdges[i];
            if (e.IsActive != 0 && e.FromRoomId == fromRoomId && e.ToRoomId == toRoomId && e.EdgeKind == edgeKind)
            {
                e.Conductance = float.IsFinite(conductance) ? MathF.Max(0.0f, conductance) : 0.0f;
                return i;
            }
        }

        if (_activeRoomEdgeCount >= _maxRoomEdges) return -1;
        int idx = _activeRoomEdgeCount++;
        _roomEdges[idx] = new RoomFluxEdge
        {
            FromRoomId = fromRoomId,
            ToRoomId = toRoomId,
            Conductance = float.IsFinite(conductance) ? MathF.Max(0.0f, conductance) : 0.0f,
            PendingTrophicFluxKg = 0.0f,
            PendingThermalFluxJ = 0.0f,
            IsActive = 1,
            EdgeKind = edgeKind,
            Reserved = 0
        };
        return idx;
    }

    public void StepRoomGraph(ulong microTickIndex, float dt)
    {
        if (!float.IsFinite(dt) || dt <= 0.0f || _activeRoomCount <= 0) return;

        // 1. Flush accumulators and run closed-mass local trophic cycling on stepping rooms
        for (int i = 0; i < _activeRoomCount; i++)
        {
            ref RoomCentroidNode r = ref _rooms[i];
            if (r.IsActive == 0 || !r.Priority.ShouldStepThisTick(microTickIndex)) continue;

            if (r.AccumulatedTrophicFluxKg != 0.0f)
            {
                r.DetritusAndCarbonMassKg = MathF.Max(0.0f, r.DetritusAndCarbonMassKg + r.AccumulatedTrophicFluxKg);
                r.AccumulatedTrophicFluxKg = 0.0f;
            }
            if (r.AccumulatedThermalFluxJ != 0.0f)
            {
                r.MeanTemperatureKelvin = MathF.Max(0.0f, r.MeanTemperatureKelvin + r.AccumulatedThermalFluxJ / UnifiedCellState.DefaultThermalCapacityJPerK);
                r.AccumulatedThermalFluxJ = 0.0f;
            }

            // Closed-carbon trophic transfer: primary production draws from DetritusAndCarbonMassKg,
            // metabolic burn & predation inefficiency return carbon to DetritusAndCarbonMassKg (C1 exact).
            float effDt = r.Priority.RateDivisor * dt;
            float capacityHeadroom = Math.Clamp(1.0f - (r.PrimaryProducerBiomassKg / r.CarryingCapacityKg), 0.0f, 1.0f);
            float producerGrowth = Math.Clamp(0.05f * effDt * r.MeanMoisture01 * capacityHeadroom * r.DetritusAndCarbonMassKg, 0.0f, r.DetritusAndCarbonMassKg * 0.2f);
            r.DetritusAndCarbonMassKg -= producerGrowth;
            r.PrimaryProducerBiomassKg += producerGrowth;

            float consumerBurn = r.PrimaryConsumerBiomassKg * Math.Clamp(0.01f * effDt, 0.0f, 0.1f);
            r.PrimaryConsumerBiomassKg -= consumerBurn;
            r.DetritusAndCarbonMassKg += consumerBurn;

            float predatorBurn = r.SecondaryConsumerBiomassKg * Math.Clamp(0.01f * effDt, 0.0f, 0.1f);
            r.SecondaryConsumerBiomassKg -= predatorBurn;
            r.DetritusAndCarbonMassKg += predatorBurn;

            r.LastStepTick = microTickIndex;
        }

        // 2. Conservative inter-room detritus/carbon and thermal equilibration across edges
        for (int eIdx = 0; eIdx < _activeRoomEdgeCount; eIdx++)
        {
            ref RoomFluxEdge edge = ref _roomEdges[eIdx];
            if (edge.IsActive == 0 || edge.Conductance <= 0.0f) continue;

            int fromIdx = FindRoomIndex(edge.FromRoomId);
            int toIdx = FindRoomIndex(edge.ToRoomId);
            if (fromIdx < 0 || toIdx < 0) continue;

            ref RoomCentroidNode from = ref _rooms[fromIdx];
            ref RoomCentroidNode to = ref _rooms[toIdx];
            bool stepFrom = from.Priority.ShouldStepThisTick(microTickIndex);
            bool stepTo = to.Priority.ShouldStepThisTick(microTickIndex);
            if (!stepFrom && !stepTo) continue;

            float alpha = Math.Clamp(edge.Conductance * dt, 0.0f, 0.20f);
            float carbonFlux = ClampConservativeMassFlux(
                alpha * (from.DetritusAndCarbonMassKg - to.DetritusAndCarbonMassKg),
                from.DetritusAndCarbonMassKg,
                to.DetritusAndCarbonMassKg,
                0.25f);

            if (stepFrom) from.DetritusAndCarbonMassKg -= carbonFlux;
            else from.AccumulatedTrophicFluxKg -= carbonFlux;

            if (stepTo) to.DetritusAndCarbonMassKg += carbonFlux;
            else to.AccumulatedTrophicFluxKg += carbonFlux;

            float tempFluxJ = alpha * UnifiedCellState.DefaultThermalCapacityJPerK * 0.5f * (from.MeanTemperatureKelvin - to.MeanTemperatureKelvin);
            if (stepFrom) from.MeanTemperatureKelvin = MathF.Max(0.0f, from.MeanTemperatureKelvin - tempFluxJ / UnifiedCellState.DefaultThermalCapacityJPerK);
            else from.AccumulatedThermalFluxJ -= tempFluxJ;

            if (stepTo) to.MeanTemperatureKelvin = MathF.Max(0.0f, to.MeanTemperatureKelvin + tempFluxJ / UnifiedCellState.DefaultThermalCapacityJPerK);
            else to.AccumulatedThermalFluxJ += tempFluxJ;
        }
    }

    // -------------------------------------------------------------------------
    // Main Discrete 60Hz Field Step, CFL Stability & Telemetry (0B GC)
    // -------------------------------------------------------------------------

    public void StepTick(ulong microTickIndex, IVoxelVolume? voxelVolume = null, CausalFluxBus? fluxBus = null)
    {
        const float dt = SimulationConstants.FixedMicroDeltaTime;

        // 1. Ingest new CausalFluxBus quanta conservatively without heap allocation
        if (fluxBus != null)
        {
            IngestCausalFluxBus(microTickIndex, fluxBus);
        }

        // 2. Sync material Onsager cache from IVoxelVolume if provided
        if (voxelVolume != null && _activeChunkCount > 0)
        {
            SyncActiveChunksFromVoxelVolume(voxelVolume);
        }

        // 3. Evaluate chunk cadence & flush multi-rate flux accumulators when ShouldStepThisTick fires
        float maxEffectiveMobility = 1.0e-6f;
        for (int slot = 0; slot < _activeChunkCount; slot++)
        {
            bool shouldStep = _chunkPriorities[slot].ShouldStepThisTick(microTickIndex);
            _chunkShouldStepThisTick[slot] = shouldStep;

            int baseIdx = slot << 12;
            if (shouldStep)
            {
                FlushChunkAccumulators(baseIdx);
            }

            // Scan chunk max effective Onsager mobility for CFL bound
            for (int i = 0; i < CellsPerChunk; i++)
            {
                ref readonly UnifiedCellState c = ref _cells[baseIdx + i];
                if ((c.Flags & (ushort)UnifiedCellFlags.Active) == 0) continue;

                float mThermal = (MathF.Max(0.0f, c.ThermalConductivityWmk) * ThermalMobilityScale) / GetCellThermalCapacity(in c);
                float mFluid = MathF.Max(0.0f, c.PermeabilityM2) * FluidMobilityScale;
                float mLocal = MathF.Max(MathF.Max(mThermal, mFluid), MathF.Max(StressDiffusionMobility, MycelialDiffusionMobility));
                if (mLocal > maxEffectiveMobility) maxEffectiveMobility = mLocal;
            }
        }

        // 4. Explicit-Euler 3D CFL stability bound: dt_max <= dx^2 / (6 * max(M))
        float dxSq = CellSpacingMeters * CellSpacingMeters;
        float dtMax3D = dxSq / (6.0f * maxEffectiveMobility);
        int substeps = Math.Clamp((int)MathF.Ceiling(dt / dtMax3D), 1, MaxCflSubsteps);
        float subDt = dt / substeps;

        // 5. Substepped conservative 3D Onsager gradient flow
        if (_activeChunkCount > 0)
        {
            int activeCells = _activeChunkCount << 12;
            for (int s = 0; s < substeps; s++)
            {
                Array.Copy(_cells, 0, _scratchCells, 0, activeCells);

                for (int slot = 0; slot < _activeChunkCount; slot++)
                {
                    StepChunkSubstep(slot, subDt);
                }

                Array.Copy(_scratchCells, 0, _cells, 0, activeCells);
            }
        }

        // 6. Step 2D Crustal Projection, Sparse Crops, and Room Centroid Graph
        StepCrustal2D(microTickIndex, dt);

        if (_activeCropCount > 0)
        {
            for (int i = 0; i < _cropSlots.Length; i++)
            {
                if (_cropSlots[i].State == SparseCropSlot.SlotOccupied)
                {
                    StepCropSlot(i, microTickIndex, dt);
                }
            }
        }

        StepRoomGraph(microTickIndex, dt);

        // 7. Recompute conserved telemetry & Lyapunov energy
        UpdateTelemetry(microTickIndex, maxEffectiveMobility, subDt, substeps);
    }

    public UnifiedFieldTelemetrySnapshot GetTelemetrySnapshot() => _telemetry;

    public float ComputeLyapunovEnergy()
    {
        double energy = 0.0;

        for (int slot = 0; slot < _activeChunkCount; slot++)
        {
            int baseIdx = slot << 12;
            ChunkCoord coord = _slotCoords[slot];
            bool hasPX = TryGetChunkSlot(coord.X + 1, coord.Y, coord.Z, out int slotPX);
            bool hasPY = TryGetChunkSlot(coord.X, coord.Y + 1, coord.Z, out int slotPY);
            bool hasPZ = TryGetChunkSlot(coord.X, coord.Y, coord.Z + 1, out int slotPZ);

            for (int ly = 0; ly < ChunkSize; ly++)
            {
                for (int lz = 0; lz < ChunkSize; lz++)
                {
                    for (int lx = 0; lx < ChunkSize; lx++)
                    {
                        int cellIdx = baseIdx | (ly << 8) | (lz << 4) | lx;
                        ref readonly UnifiedCellState c = ref _cells[cellIdx];
                        if ((c.Flags & (ushort)UnifiedCellFlags.Active) == 0) continue;

                        double dT = c.TemperatureKelvin - UnifiedCellState.DefaultTemperatureKelvin;
                        energy += 0.5e-4 * dT * dT;
                        energy += 0.5 * c.HydrostaticHeadMeters * c.HydrostaticHeadMeters;
                        energy += 0.5e-8 * c.ElasticStressPa * c.ElasticStressPa;
                        energy += 0.5 * (c.SeismicWaveVelocity * c.SeismicWaveVelocity +
                                         SeismicOmega0 * SeismicOmega0 * c.SeismicWaveAmplitude * c.SeismicWaveAmplitude);
                        energy += 0.5 * (c.NutrientCarbonMassKg * c.NutrientCarbonMassKg +
                                         c.SubstrateMoisture01 * c.SubstrateMoisture01 +
                                         c.MycelialCharge01 * c.MycelialCharge01);

                        // Wave gradient Hamiltonian terms
                        if (lx + 1 < ChunkSize)
                        {
                            double da = c.SeismicWaveAmplitude - _cells[cellIdx + 1].SeismicWaveAmplitude;
                            energy += 0.5 * SeismicWaveSpeed * SeismicWaveSpeed * da * da;
                        }
                        else if (hasPX)
                        {
                            int nIdx = (slotPX << 12) | (ly << 8) | (lz << 4);
                            double da = c.SeismicWaveAmplitude - _cells[nIdx].SeismicWaveAmplitude;
                            energy += 0.5 * SeismicWaveSpeed * SeismicWaveSpeed * da * da;
                        }

                        if (ly + 1 < ChunkSize)
                        {
                            double da = c.SeismicWaveAmplitude - _cells[cellIdx + 256].SeismicWaveAmplitude;
                            energy += 0.5 * SeismicWaveSpeed * SeismicWaveSpeed * da * da;
                        }
                        else if (hasPY)
                        {
                            int nIdx = (slotPY << 12) | (lz << 4) | lx;
                            double da = c.SeismicWaveAmplitude - _cells[nIdx].SeismicWaveAmplitude;
                            energy += 0.5 * SeismicWaveSpeed * SeismicWaveSpeed * da * da;
                        }

                        if (lz + 1 < ChunkSize)
                        {
                            double da = c.SeismicWaveAmplitude - _cells[cellIdx + 16].SeismicWaveAmplitude;
                            energy += 0.5 * SeismicWaveSpeed * SeismicWaveSpeed * da * da;
                        }
                        else if (hasPZ)
                        {
                            int nIdx = (slotPZ << 12) | (ly << 8) | lx;
                            double da = c.SeismicWaveAmplitude - _cells[nIdx].SeismicWaveAmplitude;
                            energy += 0.5 * SeismicWaveSpeed * SeismicWaveSpeed * da * da;
                        }
                    }
                }
            }
        }

        int w = CrustalWidthX;
        int d = CrustalDepthZ;
        for (int z = 0; z < d; z++)
        {
            int row = z * w;
            for (int x = 0; x < w; x++)
            {
                int idx = row + x;
                ref readonly CrustalProjectionCell cc = ref _crustal2D[idx];
                energy += 0.5e-8 * cc.ShearStressPa * cc.ShearStressPa;
                energy += 0.5 * cc.SurfaceWaterDepthMeters * cc.SurfaceWaterDepthMeters;
                energy += 0.5 * (cc.WaveVelocity * cc.WaveVelocity +
                                 SeismicOmega0 * SeismicOmega0 * cc.WaveAmplitude * cc.WaveAmplitude);
                if (x + 1 < w)
                {
                    double da = cc.WaveAmplitude - _crustal2D[idx + 1].WaveAmplitude;
                    energy += 0.5 * SeismicWaveSpeed * SeismicWaveSpeed * da * da;
                }
                if (z + 1 < d)
                {
                    double da = cc.WaveAmplitude - _crustal2D[idx + w].WaveAmplitude;
                    energy += 0.5 * SeismicWaveSpeed * SeismicWaveSpeed * da * da;
                }
            }
        }

        for (int i = 0; i < _activeRoomCount; i++)
        {
            ref readonly RoomCentroidNode r = ref _rooms[i];
            if (r.IsActive == 0) continue;
            double dT = r.MeanTemperatureKelvin - UnifiedCellState.DefaultTemperatureKelvin;
            energy += 0.5e-4 * dT * dT;
            energy += 0.5 * r.DetritusAndCarbonMassKg * r.DetritusAndCarbonMassKg;
        }

        return float.IsFinite((float)energy) ? (float)energy : 0.0f;
    }

    // -------------------------------------------------------------------------
    // Internal Solver Helpers (0B GC)
    // -------------------------------------------------------------------------

    private void IngestCausalFluxBus(ulong microTickIndex, CausalFluxBus fluxBus)
    {
        ulong currentTotal = fluxBus.TotalEmittedCount;
        if (currentTotal < _lastProcessedFluxTotalCount)
        {
            _lastProcessedFluxTotalCount = 0UL;
        }
        if (currentTotal == _lastProcessedFluxTotalCount) return;

        ulong delta = currentTotal - _lastProcessedFluxTotalCount;
        int toRead = (int)Math.Min(delta, (ulong)CausalFluxBus.Capacity);
        int copied = fluxBus.CopyRecent(_fluxScratch.AsSpan(0, toRead));
        _lastProcessedFluxTotalCount = currentTotal;

        for (int i = 0; i < copied; i++)
        {
            ref readonly CausalFluxQuantum q = ref _fluxScratch[i];
            if (q.Kind == CausalFluxKind.None || !float.IsFinite(q.Magnitude) || q.Magnitude <= 0.0f) continue;

            int wx = (int)MathF.Floor(q.WorldPosition.X);
            int wy = (int)MathF.Floor(q.WorldPosition.Y);
            int wz = (int)MathF.Floor(q.WorldPosition.Z);

            switch (q.Kind)
            {
                case CausalFluxKind.Thermal:
                    AccumulateThermalFlux(wx, wy, wz, q.Magnitude);
                    break;
                case CausalFluxKind.HydrologyPressure:
                    AccumulateFluidFlux(wx, wy, wz, q.Magnitude);
                    break;
                case CausalFluxKind.StructuralCaveIn:
                case CausalFluxKind.KineticShockwave:
                case CausalFluxKind.SeismicStrain:
                    AccumulateStressImpulse(wx, wy, wz, q.Magnitude);
                    if (IsInCrustalBounds(wx, wz))
                    {
                        _crustal2D[wz * CrustalWidthX + wx].AccumulatedStressImpulseNs += q.Magnitude;
                        _crustal2D[wz * CrustalWidthX + wx].LastImpulseTick = microTickIndex;
                    }
                    break;
                case CausalFluxKind.BioElectricSomatic:
                    AccumulateTrophicFlux(wx, wy, wz, q.Magnitude * 0.01f);
                    break;
            }
        }
    }

    private void SyncActiveChunksFromVoxelVolume(IVoxelVolume voxelVolume)
    {
        for (int slot = 0; slot < _activeChunkCount; slot++)
        {
            ChunkCoord coord = _slotCoords[slot];
            int baseWx = coord.X << 4;
            int baseWy = coord.Y << 4;
            int baseWz = coord.Z << 4;
            int baseIdx = slot << 12;

            for (int ly = 0; ly < ChunkSize; ly++)
            {
                int wy = baseWy + ly;
                for (int lz = 0; lz < ChunkSize; lz++)
                {
                    int wz = baseWz + lz;
                    for (int lx = 0; lx < ChunkSize; lx++)
                    {
                        int wx = baseWx + lx;
                        Voxel v = voxelVolume.GetVoxel(wx, wy, wz);
                        ref UnifiedCellState c = ref _cells[baseIdx | (ly << 8) | (lz << 4) | lx];

                        ushort matRaw = (ushort)v.Material;
                        bool firstInit = (c.Flags & (ushort)UnifiedCellFlags.InitializedFromVoxel) == 0;
                        if (!firstInit && c.MaterialIdRaw == matRaw) continue;

                        c.MaterialIdRaw = matRaw;
                        c.Flags |= (ushort)UnifiedCellFlags.InitializedFromVoxel;
                        if (v.IsSolid) c.Flags |= (ushort)UnifiedCellFlags.Solid;
                        else c.Flags &= (ushort)~UnifiedCellFlags.Solid;

                        if (v.IsFluid) c.Flags |= (ushort)UnifiedCellFlags.Fluid;
                        else c.Flags &= (ushort)~UnifiedCellFlags.Fluid;

                        RawMaterialProperties props = MaterialRegistry.GetProperties(v.Material);
                        switch (props.Category)
                        {
                            case MaterialCategory.Metal:
                                c.ThermalConductivityWmk = 45.0f;
                                c.PermeabilityM2 = 1.0e-9f;
                                c.AcousticImpedance = MathF.Max(1.0f, props.SolidDensity * 5.0f);
                                break;
                            case MaterialCategory.Soil:
                            case MaterialCategory.Organic:
                                c.ThermalConductivityWmk = 1.2f;
                                c.PermeabilityM2 = 5.0e-5f;
                                c.AcousticImpedance = MathF.Max(1.0f, props.SolidDensity * 1.2f);
                                break;
                            case MaterialCategory.Liquid:
                            case MaterialCategory.Gas:
                                c.ThermalConductivityWmk = 0.6f;
                                c.PermeabilityM2 = 1.0e-4f;
                                c.AcousticImpedance = 1.5f;
                                break;
                            default:
                                c.ThermalConductivityWmk = v.Material == MaterialId.None ? 0.8f : 2.8f;
                                c.PermeabilityM2 = v.Material == MaterialId.None ? 1.0e-4f : 2.0e-7f;
                                c.AcousticImpedance = v.Material == MaterialId.None ? 0.4f : MathF.Max(1.0f, props.SolidDensity * 3.0f);
                                break;
                        }

                        if (firstInit)
                        {
                            if (v.FluidVolume > 0 && c.WaterMassKg <= 0.0f)
                            {
                                c.WaterMassKg = v.FluidSlider * WaterDensityKgPerM3;
                                c.HydrostaticHeadMeters = v.FluidSlider;
                            }
                            if (v.TemperatureK > 0 && MathF.Abs(c.TemperatureKelvin - UnifiedCellState.DefaultTemperatureKelvin) < 1e-3f)
                            {
                                float cap = GetCellThermalCapacity(in c);
                                c.TemperatureKelvin = v.TemperatureK;
                                c.ThermalEnthalpyJ = (v.TemperatureK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
                            }
                        }
                    }
                }
            }
        }
    }

    private void FlushChunkAccumulators(int baseIdx)
    {
        for (int i = 0; i < CellsPerChunk; i++)
        {
            ref UnifiedCellState c = ref _cells[baseIdx + i];
            if (c.AccumulatedThermalFluxJ != 0.0f)
            {
                float cap = GetCellThermalCapacity(in c);
                float prevH = c.ThermalEnthalpyJ;
                float nextH = prevH + c.AccumulatedThermalFluxJ;
                float applied = nextH - prevH;
                c.ThermalEnthalpyJ = nextH;
                c.TemperatureKelvin = MathF.Max(0.0f, c.TemperatureKelvin + applied / cap);
                c.AccumulatedThermalFluxJ -= applied;
            }
            if (c.AccumulatedFluidFluxKg != 0.0f)
            {
                c.WaterMassKg = MathF.Max(0.0f, c.WaterMassKg + c.AccumulatedFluidFluxKg);
                c.HydrostaticHeadMeters = c.WaterMassKg / WaterDensityKgPerM3;
                c.AccumulatedFluidFluxKg = 0.0f;
            }
            if (c.AccumulatedStressImpulseNs != 0.0f)
            {
                c.ElasticStressPa += c.AccumulatedStressImpulseNs;
                c.AccumulatedStressImpulseNs = 0.0f;
            }
            if (c.AccumulatedTrophicFluxKg != 0.0f)
            {
                c.NutrientCarbonMassKg = MathF.Max(0.0f, c.NutrientCarbonMassKg + c.AccumulatedTrophicFluxKg);
                c.AccumulatedTrophicFluxKg = 0.0f;
            }
        }
    }

    private void StepChunkSubstep(int slot, float subDt)
    {
        bool stepSelf = _chunkShouldStepThisTick[slot];
        ChunkCoord coord = _slotCoords[slot];
        float effSubDt = stepSelf ? subDt * _chunkPriorities[slot].RateDivisor : subDt;

        bool hasPX = TryGetChunkSlot(coord.X + 1, coord.Y, coord.Z, out int slotPX);
        bool hasNX = TryGetChunkSlot(coord.X - 1, coord.Y, coord.Z, out int slotNX);
        bool hasPY = TryGetChunkSlot(coord.X, coord.Y + 1, coord.Z, out int slotPY);
        bool hasNY = TryGetChunkSlot(coord.X, coord.Y - 1, coord.Z, out int slotNY);
        bool hasPZ = TryGetChunkSlot(coord.X, coord.Y, coord.Z + 1, out int slotPZ);
        bool hasNZ = TryGetChunkSlot(coord.X, coord.Y, coord.Z - 1, out int slotNZ);

        bool stepPX = hasPX && _chunkShouldStepThisTick[slotPX];
        bool stepNX = hasNX && _chunkShouldStepThisTick[slotNX];
        bool stepPY = hasPY && _chunkShouldStepThisTick[slotPY];
        bool stepNY = hasNY && _chunkShouldStepThisTick[slotNY];
        bool stepPZ = hasPZ && _chunkShouldStepThisTick[slotPZ];
        bool stepNZ = hasNZ && _chunkShouldStepThisTick[slotNZ];

        int baseIdx = slot << 12;
        float invDxSq = 1.0f / (CellSpacingMeters * CellSpacingMeters);
        float cSq = SeismicWaveSpeed * SeismicWaveSpeed * invDxSq;
        float waveDampInv = 1.0f / (1.0f + SeismicDamping * effSubDt);

        for (int ly = 0; ly < ChunkSize; ly++)
        {
            for (int lz = 0; lz < ChunkSize; lz++)
            {
                for (int lx = 0; lx < ChunkSize; lx++)
                {
                    int idxA = baseIdx | (ly << 8) | (lz << 4) | lx;
                    ref readonly UnifiedCellState a = ref _cells[idxA];
                    if ((a.Flags & (ushort)UnifiedCellFlags.Active) == 0) continue;

                    // +X face (internal when lx < 15, boundary when lx == 15)
                    if (lx + 1 < ChunkSize)
                    {
                        if (stepSelf)
                        {
                            ExchangeCellPair(idxA, idxA + 1, true, true, effSubDt, invDxSq);
                        }
                    }
                    else if (hasPX && (stepSelf || stepPX))
                    {
                        int idxB = (slotPX << 12) | (ly << 8) | (lz << 4);
                        float pairDt = stepSelf ? effSubDt : subDt * _chunkPriorities[slotPX].RateDivisor;
                        ExchangeCellPair(idxA, idxB, stepSelf, stepPX, pairDt, invDxSq);
                    }

                    // -X boundary handled only when self steps and NX is throttled (avoids double visit)
                    if (lx == 0 && stepSelf && hasNX && !stepNX)
                    {
                        int idxPrev = (slotNX << 12) | (ly << 8) | (lz << 4) | 15;
                        ExchangeCellPair(idxPrev, idxA, false, true, effSubDt, invDxSq);
                    }

                    // +Y face
                    if (ly + 1 < ChunkSize)
                    {
                        if (stepSelf)
                        {
                            ExchangeCellPair(idxA, idxA + 256, true, true, effSubDt, invDxSq);
                        }
                    }
                    else if (hasPY && (stepSelf || stepPY))
                    {
                        int idxB = (slotPY << 12) | (lz << 4) | lx;
                        float pairDt = stepSelf ? effSubDt : subDt * _chunkPriorities[slotPY].RateDivisor;
                        ExchangeCellPair(idxA, idxB, stepSelf, stepPY, pairDt, invDxSq);
                    }

                    if (ly == 0 && stepSelf && hasNY && !stepNY)
                    {
                        int idxPrev = (slotNY << 12) | (15 << 8) | (lz << 4) | lx;
                        ExchangeCellPair(idxPrev, idxA, false, true, effSubDt, invDxSq);
                    }

                    // +Z face
                    if (lz + 1 < ChunkSize)
                    {
                        if (stepSelf)
                        {
                            ExchangeCellPair(idxA, idxA + 16, true, true, effSubDt, invDxSq);
                        }
                    }
                    else if (hasPZ && (stepSelf || stepPZ))
                    {
                        int idxB = (slotPZ << 12) | (ly << 8) | lx;
                        float pairDt = stepSelf ? effSubDt : subDt * _chunkPriorities[slotPZ].RateDivisor;
                        ExchangeCellPair(idxA, idxB, stepSelf, stepPZ, pairDt, invDxSq);
                    }

                    if (lz == 0 && stepSelf && hasNZ && !stepNZ)
                    {
                        int idxPrev = (slotNZ << 12) | (ly << 8) | (15 << 4) | lx;
                        ExchangeCellPair(idxPrev, idxA, false, true, effSubDt, invDxSq);
                    }

                    // Damped 3D seismic wave integration on stepping cells
                    if (stepSelf && (a.SeismicWaveAmplitude != 0.0f || a.SeismicWaveVelocity != 0.0f))
                    {
                        float aPX = lx + 1 < ChunkSize ? _cells[idxA + 1].SeismicWaveAmplitude : (hasPX ? _cells[(slotPX << 12) | (ly << 8) | (lz << 4)].SeismicWaveAmplitude : a.SeismicWaveAmplitude);
                        float aNX = lx > 0 ? _cells[idxA - 1].SeismicWaveAmplitude : (hasNX ? _cells[(slotNX << 12) | (ly << 8) | (lz << 4) | 15].SeismicWaveAmplitude : a.SeismicWaveAmplitude);
                        float aPY = ly + 1 < ChunkSize ? _cells[idxA + 256].SeismicWaveAmplitude : (hasPY ? _cells[(slotPY << 12) | (lz << 4) | lx].SeismicWaveAmplitude : a.SeismicWaveAmplitude);
                        float aNY = ly > 0 ? _cells[idxA - 256].SeismicWaveAmplitude : (hasNY ? _cells[(slotNY << 12) | (15 << 8) | (lz << 4) | lx].SeismicWaveAmplitude : a.SeismicWaveAmplitude);
                        float aPZ = lz + 1 < ChunkSize ? _cells[idxA + 16].SeismicWaveAmplitude : (hasPZ ? _cells[(slotPZ << 12) | (ly << 8) | lx].SeismicWaveAmplitude : a.SeismicWaveAmplitude);
                        float aNZ = lz > 0 ? _cells[idxA - 16].SeismicWaveAmplitude : (hasNZ ? _cells[(slotNZ << 12) | (ly << 8) | (15 << 4) | lx].SeismicWaveAmplitude : a.SeismicWaveAmplitude);

                        float lapA = (aPX + aNX + aPY + aNY + aPZ + aNZ) - 6.0f * a.SeismicWaveAmplitude;
                        float accel = cSq * lapA - (SeismicOmega0 * SeismicOmega0 * a.SeismicWaveAmplitude);
                        float nextVel = (a.SeismicWaveVelocity + effSubDt * accel) * waveDampInv;
                        float nextAmp = a.SeismicWaveAmplitude + effSubDt * nextVel;

                        _scratchCells[idxA].SeismicWaveVelocity = MathF.Abs(nextVel) < 1e-7f ? 0.0f : nextVel;
                        _scratchCells[idxA].SeismicWaveAmplitude = MathF.Abs(nextAmp) < 1e-7f ? 0.0f : nextAmp;
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ExchangeCellPair(int idxA, int idxB, bool stepA, bool stepB, float dt, float invDxSq)
    {
        ref readonly UnifiedCellState a = ref _cells[idxA];
        ref readonly UnifiedCellState b = ref _cells[idxB];
        if ((b.Flags & (ushort)UnifiedCellFlags.Active) == 0) return;

        // 1. Cluster 1: Thermal Onsager Diffusion (harmonic mean conductivity, CFL-clamped)
        float kHarm = HarmonicMean(a.ThermalConductivityWmk, b.ThermalConductivityWmk) * ThermalMobilityScale;
        float capA = GetCellThermalCapacity(in a);
        float capB = GetCellThermalCapacity(in b);
        float capEff = MathF.Min(capA, capB);
        float alphaThermal = MathF.Min((kHarm / capEff) * dt * invDxSq, MaxFaceCourant3D);
        float fluxThermalJ = alphaThermal * capEff * (a.TemperatureKelvin - b.TemperatureKelvin);

        if (fluxThermalJ != 0.0f)
        {
            if (stepA)
            {
                float prevA = _scratchCells[idxA].ThermalEnthalpyJ;
                float nextA = prevA - fluxThermalJ;
                float actualDeltaA = nextA - prevA;
                _scratchCells[idxA].ThermalEnthalpyJ = nextA;
                _scratchCells[idxA].TemperatureKelvin = MathF.Max(0.0f, _scratchCells[idxA].TemperatureKelvin + (actualDeltaA / capA));
                float residualA = (-fluxThermalJ) - actualDeltaA;
                if (residualA != 0.0f)
                {
                    _scratchCells[idxA].AccumulatedThermalFluxJ += residualA;
                }
            }
            else
            {
                _scratchCells[idxA].AccumulatedThermalFluxJ -= fluxThermalJ;
            }

            if (stepB)
            {
                float prevB = _scratchCells[idxB].ThermalEnthalpyJ;
                float nextB = prevB + fluxThermalJ;
                float actualDeltaB = nextB - prevB;
                _scratchCells[idxB].ThermalEnthalpyJ = nextB;
                _scratchCells[idxB].TemperatureKelvin = MathF.Max(0.0f, _scratchCells[idxB].TemperatureKelvin + (actualDeltaB / capB));
                float residualB = fluxThermalJ - actualDeltaB;
                if (residualB != 0.0f)
                {
                    _scratchCells[idxB].AccumulatedThermalFluxJ += residualB;
                }
            }
            else
            {
                _scratchCells[idxB].AccumulatedThermalFluxJ += fluxThermalJ;
            }
        }

        // 2. Cluster 3: Darcy Fluid Mass Exchange (harmonic permeability, CFL-clamped, non-negative mass)
        float permHarm = HarmonicMean(a.PermeabilityM2, b.PermeabilityM2);
        float alphaFluid = MathF.Min(permHarm * FluidMobilityScale * dt * invDxSq, MaxFaceCourant3D);
        float rawFluidFluxKg = alphaFluid * WaterDensityKgPerM3 * (a.HydrostaticHeadMeters - b.HydrostaticHeadMeters);
        float fluidFluxKg = ClampConservativeMassFlux(rawFluidFluxKg, a.WaterMassKg, b.WaterMassKg, MaxFaceCourant3D);

        if (fluidFluxKg != 0.0f)
        {
            if (stepA)
            {
                _scratchCells[idxA].WaterMassKg = MathF.Max(0.0f, _scratchCells[idxA].WaterMassKg - fluidFluxKg);
                _scratchCells[idxA].HydrostaticHeadMeters = _scratchCells[idxA].WaterMassKg / WaterDensityKgPerM3;
            }
            else
            {
                _scratchCells[idxA].AccumulatedFluidFluxKg -= fluidFluxKg;
            }

            if (stepB)
            {
                _scratchCells[idxB].WaterMassKg = MathF.Max(0.0f, _scratchCells[idxB].WaterMassKg + fluidFluxKg);
                _scratchCells[idxB].HydrostaticHeadMeters = _scratchCells[idxB].WaterMassKg / WaterDensityKgPerM3;
            }
            else
            {
                _scratchCells[idxB].AccumulatedFluidFluxKg += fluidFluxKg;
            }
        }

        // 3. Cluster 2: Structural Elastic Stress Diffusion (acoustic-impedance gated, CFL-clamped)
        float zCouple = (a.AcousticImpedance > 0.0f && b.AcousticImpedance > 0.0f)
            ? Math.Clamp(HarmonicMean(a.AcousticImpedance, b.AcousticImpedance) / DefaultRockAcousticImpedance, 0.05f, 1.0f)
            : 0.0f;
        float alphaStress = MathF.Min(StressDiffusionMobility * zCouple * dt * invDxSq, MaxFaceCourant3D);
        float stressFlux = alphaStress * (a.ElasticStressPa - b.ElasticStressPa);
        if (stressFlux != 0.0f)
        {
            if (stepA) _scratchCells[idxA].ElasticStressPa -= stressFlux;
            else _scratchCells[idxA].AccumulatedStressImpulseNs -= stressFlux;

            if (stepB) _scratchCells[idxB].ElasticStressPa += stressFlux;
            else _scratchCells[idxB].AccumulatedStressImpulseNs += stressFlux;
        }

        // 4. Cluster 4: Trophic Carbon, Substrate Moisture & Mycelial Potential Diffusion
        float alphaTrophic = MathF.Min(TrophicDiffusionMobility * dt * invDxSq, MaxFaceCourant3D);
        float carbonFlux = ClampConservativeMassFlux(
            alphaTrophic * (a.NutrientCarbonMassKg - b.NutrientCarbonMassKg),
            a.NutrientCarbonMassKg,
            b.NutrientCarbonMassKg,
            MaxFaceCourant3D);

        if (carbonFlux != 0.0f)
        {
            if (stepA) _scratchCells[idxA].NutrientCarbonMassKg = MathF.Max(0.0f, _scratchCells[idxA].NutrientCarbonMassKg - carbonFlux);
            else _scratchCells[idxA].AccumulatedTrophicFluxKg -= carbonFlux;

            if (stepB) _scratchCells[idxB].NutrientCarbonMassKg = MathF.Max(0.0f, _scratchCells[idxB].NutrientCarbonMassKg + carbonFlux);
            else _scratchCells[idxB].AccumulatedTrophicFluxKg += carbonFlux;
        }

        float alphaMoisture = MathF.Min(MoistureDiffusionMobility * dt * invDxSq, MaxFaceCourant3D);
        float moistureFlux = alphaMoisture * (a.SubstrateMoisture01 - b.SubstrateMoisture01);
        if (moistureFlux != 0.0f)
        {
            if (stepA) _scratchCells[idxA].SubstrateMoisture01 = Math.Clamp(_scratchCells[idxA].SubstrateMoisture01 - moistureFlux, 0.0f, 1.0f);
            if (stepB) _scratchCells[idxB].SubstrateMoisture01 = Math.Clamp(_scratchCells[idxB].SubstrateMoisture01 + moistureFlux, 0.0f, 1.0f);
        }

        float alphaMyc = MathF.Min(MycelialDiffusionMobility * dt * invDxSq, MaxFaceCourant3D);
        float mycFlux = alphaMyc * (a.MycelialCharge01 - b.MycelialCharge01);
        if (mycFlux != 0.0f)
        {
            if (stepA) _scratchCells[idxA].MycelialCharge01 = Math.Clamp(_scratchCells[idxA].MycelialCharge01 - mycFlux, 0.0f, 1.0f);
            if (stepB) _scratchCells[idxB].MycelialCharge01 = Math.Clamp(_scratchCells[idxB].MycelialCharge01 + mycFlux, 0.0f, 1.0f);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetCellThermalCapacity(in UnifiedCellState cell)
    {
        float waterCap = MathF.Max(0.0f, cell.WaterMassKg) * 4184.0f;
        return UnifiedCellState.DefaultThermalCapacityJPerK + waterCap;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float HarmonicMean(float a, float b)
    {
        if (a <= 0.0f || b <= 0.0f) return 0.0f;
        return (2.0f * a * b) / (a + b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ClampConservativeMassFlux(float desiredFlux, float massA, float massB, float maxFraction)
    {
        if (desiredFlux > 0.0f)
        {
            return MathF.Min(desiredFlux, MathF.Max(0.0f, massA) * maxFraction);
        }
        if (desiredFlux < 0.0f)
        {
            return -MathF.Min(-desiredFlux, MathF.Max(0.0f, massB) * maxFraction);
        }
        return 0.0f;
    }

    private void UpdateTelemetry(ulong microTickIndex, float maxEffectiveMobility, float appliedSubstepDt, int substeps)
    {
        double totalThermalJ = 0.0;
        double totalFluidSiltKg = 0.0;
        double totalTrophicKg = 0.0;

        for (int slot = 0; slot < _activeChunkCount; slot++)
        {
            int baseIdx = slot << 12;
            for (int i = 0; i < CellsPerChunk; i++)
            {
                ref readonly UnifiedCellState c = ref _cells[baseIdx + i];
                if ((c.Flags & (ushort)UnifiedCellFlags.Active) == 0) continue;

                totalThermalJ += c.ThermalEnthalpyJ + c.AccumulatedThermalFluxJ;
                totalFluidSiltKg += c.WaterMassKg + c.SiltMassKg + c.SteamMassKg + c.AccumulatedFluidFluxKg;
                totalTrophicKg += c.NutrientCarbonMassKg + c.AccumulatedTrophicFluxKg;
            }
        }

        for (int i = 0; i < _crustal2D.Length; i++)
        {
            ref readonly CrustalProjectionCell cc = ref _crustal2D[i];
            totalFluidSiltKg += cc.RunoffMassKg + cc.SiltLoadKg + cc.AccumulatedRunoffFluxKg + cc.AccumulatedSiltFluxKg;
        }

        if (_activeCropCount > 0)
        {
            for (int i = 0; i < _cropSlots.Length; i++)
            {
                if (_cropSlots[i].State == SparseCropSlot.SlotOccupied)
                {
                    totalTrophicKg += _cropSlots[i].BiomassKg + _cropSlots[i].AccumulatedTrophicFluxKg;
                }
            }
        }

        for (int i = 0; i < _activeRoomCount; i++)
        {
            ref readonly RoomCentroidNode r = ref _rooms[i];
            if (r.IsActive == 0) continue;
            totalThermalJ += r.AccumulatedThermalFluxJ;
            totalTrophicKg += r.TotalBiomassAndCarbonKg;
        }

        float lyapunov = ComputeLyapunovEnergy();

        _telemetry = new UnifiedFieldTelemetrySnapshot
        {
            MicroTickIndex = microTickIndex,
            ActiveChunkCount = _activeChunkCount,
            CrustalWidthX = CrustalWidthX,
            CrustalDepthZ = CrustalDepthZ,
            ActiveCropCount = _activeCropCount,
            ActiveRoomCount = _activeRoomCount,
            TotalThermalEnthalpyJ = float.IsFinite((float)totalThermalJ) ? (float)totalThermalJ : 0.0f,
            TotalFluidAndSiltMassKg = float.IsFinite((float)totalFluidSiltKg) ? (float)totalFluidSiltKg : 0.0f,
            TotalTrophicBiomassKg = float.IsFinite((float)totalTrophicKg) ? (float)totalTrophicKg : 0.0f,
            TotalLyapunovEnergy = lyapunov,
            MaxEffectiveMobility = maxEffectiveMobility,
            AppliedCflSubstepDt = appliedSubstepDt,
            CflSubstepsThisTick = substeps
        };
    }
}
