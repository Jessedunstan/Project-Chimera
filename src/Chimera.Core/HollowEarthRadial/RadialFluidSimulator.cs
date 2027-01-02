using System;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Unmanaged continuous Planetoid Waterfall emitter state (Sprint 4).
/// Water spills off a floating planetoid rim and cascades radially outward toward the Hollow Earth shell.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RadialPlanetoidWaterfallEmitter
{
    public int Id;
    public int PlanetoidIndex;
    public Vector3 SourcePosition;
    public Vector3 RadialOutwardDir;
    public Vector3 FlowTargetPosition;
    public float WidthMeters;
    public float DropDistanceMeters;
    public float FlowRateLitersPerSec;
    public float PlumePhase;
    public byte Active;
    public byte InjectsIntoFluidGrid;
    private ushort _pad;
}

/// <summary>
/// Unmanaged continuous cliff/arch/monolith Waterfall emitter state.
/// Injects fluid into plunge-pool cells on the radial fluid grid with bounded steady-state drain.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RadialCliffWaterfallEmitter
{
    public int Id;
    public Vector3 SourcePosition;
    public Vector3 RadialOutwardDir;
    public Vector3 PlungeTargetPosition;
    public float WidthMeters;
    public float DropDistanceMeters;
    public float FlowRateLitersPerSec;
    public float PlumePhase;
    public byte Active;
    public byte InjectsIntoFluidGrid;
    private ushort _pad;
}

/// <summary>
/// Unmanaged Outer Mana Sea Breach state (Sprint 5).
/// High-pressure bioluminescent Mana Sea water at <c>OuterRadius..ManaSeaOuterRadius</c>
/// surges radially inward toward the Hollow Earth interior cavity when fractured.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct OuterManaSeaBreachState
{
    public int Id;
    public Vector3 BreachPosition;
    public Vector3 InwardJetDirection;
    public float OuterRadiusMeters;
    public float PressureHeadKPa;
    public float JetLengthMeters;
    public float JetRadiusMeters;
    public float SurgeIntensity01;
    public ulong TriggeredTick;
    public ulong DurationTicks;
    public int LinkedSluiceIndex;
    public byte IsActive;
    public byte SealedBySluice;
    private ushort _pad;
}

/// <summary>
/// Unmanaged event emitted when an Outer Mana Sea Breach discharges a pressure surge.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct OuterManaSeaBreachSurgeEvent
{
    public readonly int BreachId;
    public readonly Vector3 Position;
    public readonly Vector3 InwardDirection;
    public readonly float PressureHeadKPa;
    public readonly ulong TickIndex;

    public OuterManaSeaBreachSurgeEvent(
        int breachId,
        Vector3 position,
        Vector3 inwardDirection,
        float pressureHeadKPa,
        ulong tickIndex)
    {
        BreachId = breachId;
        Position = position;
        InwardDirection = inwardDirection;
        PressureHeadKPa = pressureHeadKPa;
        TickIndex = tickIndex;
    }
}

/// <summary>
/// Unmanaged Abyssal Pressure Hydro-Puzzle sluice &amp; pressure-plate node (Sprint 5).
/// Unlocks mana flow when hydrostatic fluid pressure on the plate reaches <see cref="RequiredPressureKPa"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AbyssalHydroPuzzleNode
{
    public int Id;
    public Vector3 PlatePosition;
    public Vector3 SluiceGatePosition;
    public Vector3 NormalUp;
    public Vector3 FlowDirection;
    public float RequiredPressureKPa;
    public float CurrentPressureKPa;
    public float InjectedPressureBoostKPa;
    public float GateOpenProgress01;
    public float PlateDepress01;
    public int LinkedBreachIndex;
    public byte IsPressurized;
    public byte IsUnlocked;
    public byte LatchUnlocked;
    private byte _pad;
}

/// <summary>
/// Unmanaged summary receipt produced by <see cref="RadialFluidSimulator.RunPreSpawnHydrologyAndErosionWarmup"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct RadialHydrologyWarmupReceipt
{
    public readonly int TicksExecuted;
    public readonly int InitialActiveCells;
    public readonly int FinalActiveCells;
    public readonly int TotalWaterVolume;
    public readonly int SiltScouredCount;
    public readonly int SiltDepositedCount;
    public readonly int ErodedChannelVoxels;
    public readonly int SyncedWorldVoxels;
    public readonly float ElapsedMilliseconds;

    public RadialHydrologyWarmupReceipt(
        int ticksExecuted,
        int initialActiveCells,
        int finalActiveCells,
        int totalWaterVolume,
        int siltScouredCount,
        int siltDepositedCount,
        int erodedChannelVoxels,
        int syncedWorldVoxels,
        float elapsedMilliseconds)
    {
        TicksExecuted = ticksExecuted;
        InitialActiveCells = initialActiveCells;
        FinalActiveCells = finalActiveCells;
        TotalWaterVolume = totalWaterVolume;
        SiltScouredCount = siltScouredCount;
        SiltDepositedCount = siltDepositedCount;
        ErodedChannelVoxels = erodedChannelVoxels;
        SyncedWorldVoxels = syncedWorldVoxels;
        ElapsedMilliseconds = elapsedMilliseconds;
    }
}

/// <summary>
/// Unmanaged snapshot of an active fluid cell produced by iterating <see cref="RadialFluidSimulator.ActiveIndices"/>
/// directly (0-byte steady-state GC, avoiding full 3D bounding-box scans).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct RadialActiveFluidCellSample : IEquatable<RadialActiveFluidCellSample>
{
    public readonly int WorldX;
    public readonly int WorldY;
    public readonly int WorldZ;
    public readonly byte WaterDepth;
    public readonly byte MudSilt;
    public readonly byte IsConfined;
    private readonly byte _pad;
    public readonly float PressureHeadKPa;

    public RadialActiveFluidCellSample(
        int worldX,
        int worldY,
        int worldZ,
        byte waterDepth,
        byte mudSilt,
        bool isConfined,
        float pressureHeadKPa)
    {
        WorldX = worldX;
        WorldY = worldY;
        WorldZ = worldZ;
        WaterDepth = waterDepth;
        MudSilt = mudSilt;
        IsConfined = isConfined ? (byte)1 : (byte)0;
        _pad = 0;
        PressureHeadKPa = pressureHeadKPa;
    }

    public bool Equals(RadialActiveFluidCellSample other) =>
        WorldX == other.WorldX &&
        WorldY == other.WorldY &&
        WorldZ == other.WorldZ &&
        WaterDepth == other.WaterDepth &&
        MudSilt == other.MudSilt &&
        IsConfined == other.IsConfined &&
        PressureHeadKPa.Equals(other.PressureHeadKPa);

    public override bool Equals(object? obj) => obj is RadialActiveFluidCellSample other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(WorldX, WorldY, WorldZ, WaterDepth, PressureHeadKPa);
}

/// <summary>
/// Pure C# 60Hz 3D pressurized hydrology simulator for Hollow Earth radial gravity.
/// Reuses <see cref="DfPressurizedFluidCell"/> (0-7 WaterDepth, 0-3 MudSilt, PressureHeadKPa,
/// IsConfined, FlowVelocityX/Y/Z) over a preallocated bounded 3D grid covering the carved hollow sphere.
/// Ranks all 6 cardinal neighbors per cell by <c>dot(neighborDir, gDir)</c> where
/// <c>gDir = normalize(cellWorldPos - sphereCenter)</c>, so fluid falls radially outward (<c>dot &gt; 0</c>),
/// spreads tangentially (<c>|dot| ~ 0</c>), and rises radially inward (<c>dot &lt; 0</c>) only under
/// confined hydrostatic pressure. Zero <c>-Y</c> hardcoded gravity; 0-byte steady-state GC allocation.
/// </summary>
public sealed class RadialFluidSimulator
{
    public const int DefaultMaxActiveCellsPerTick = 512;
    public const int MaxWaterfallEmitters = 16;
    public const int MaxCliffWaterfallEmitters = 128;
    public const int MaxManaSeaBreaches = 8;
    public const int MaxHydroPuzzles = 8;
    public const int MaxManaSeaSurgeEvents = 16;
    private const float OutwardFallDotMin = 0.15f;
    private const float TangentialDotMax = 0.40f;
    private const float InwardDotMax = -0.25f;
    private const float FixedDt = 1.0f / 60.0f;

    // 6 cardinal direction unit vectors matching DirX/Y/Z tables.
    private static readonly int[] DirX = { 1, -1, 0, 0, 0, 0 };
    private static readonly int[] DirY = { 0, 0, 1, -1, 0, 0 };
    private static readonly int[] DirZ = { 0, 0, 0, 0, 1, -1 };

    public Vector3 SphereCenter { get; private set; }
    public float GravitySign { get; private set; }
    public int OriginX { get; private set; }
    public int OriginY { get; private set; }
    public int OriginZ { get; private set; }
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }
    public int TotalCellCount { get; }

    public float FluidDensityKgM3 { get; set; } = 1000.0f;
    public float GravityMs2 { get; set; } = 9.81f;
    public float ErosionVelocityThreshold { get; set; } = 2.0f;
    public float DepositionVelocityThreshold { get; set; } = 0.5f;
    public bool EnableWallBlowouts { get; set; } = true;
    public int MaxActiveCellsPerTick { get; set; } = DefaultMaxActiveCellsPerTick;

    public int TotalWallBlowouts { get; private set; }
    public int TotalSiltScoured { get; private set; }
    public int TotalSiltDeposited { get; private set; }
    public float MaxPressureHeadObserved { get; private set; }
    public int ActiveCellCount => _activeCount;
    public int LastTickProcessedCells { get; private set; }

    private readonly DfPressurizedFluidCell[] _cells;
    private readonly DfPressurizedFluidCell[] _scratch;
    private readonly Vector3[] _gDirs;
    private readonly float[] _radii;
    private readonly int[] _activeIndices;
    private readonly int[] _priorityIndices;
    private readonly int[] _stepBatch;
    private readonly byte[] _activeFlags;
    private readonly byte[] _priorityFlags;
    private readonly uint[] _batchStamp;
    private readonly DfHydrologyBreachEvent[] _breachBuffer = new DfHydrologyBreachEvent[64];
    private readonly RadialPlanetoidWaterfallEmitter[] _waterfallEmitters = new RadialPlanetoidWaterfallEmitter[MaxWaterfallEmitters];
    private readonly RadialCliffWaterfallEmitter[] _cliffWaterfallEmitters = new RadialCliffWaterfallEmitter[MaxCliffWaterfallEmitters];
    private readonly OuterManaSeaBreachState[] _manaSeaBreaches = new OuterManaSeaBreachState[MaxManaSeaBreaches];
    private readonly OuterManaSeaBreachSurgeEvent[] _manaSeaSurgeEvents = new OuterManaSeaBreachSurgeEvent[MaxManaSeaSurgeEvents];
    private readonly AbyssalHydroPuzzleNode[] _hydroPuzzles = new AbyssalHydroPuzzleNode[MaxHydroPuzzles];

    private int _activeCount;
    private int _activeRingCursor;
    private int _priorityHead;
    private int _priorityTail;
    private int _priorityCount;
    private uint _currentBatchStamp;
    private int _drainCursor;
    private int _breachCount;
    private int _waterfallEmitterCount;
    private int _cliffWaterfallEmitterCount;
    private int _manaSeaBreachCount;
    private int _manaSeaSurgeEventCount;
    private int _hydroPuzzleCount;

    public ReadOnlySpan<RadialPlanetoidWaterfallEmitter> WaterfallEmitters => _waterfallEmitters.AsSpan(0, _waterfallEmitterCount);
    public ReadOnlySpan<RadialCliffWaterfallEmitter> CliffWaterfallEmitters => _cliffWaterfallEmitters.AsSpan(0, _cliffWaterfallEmitterCount);
    public ReadOnlySpan<OuterManaSeaBreachState> ManaSeaBreaches => _manaSeaBreaches.AsSpan(0, _manaSeaBreachCount);
    public ReadOnlySpan<AbyssalHydroPuzzleNode> HydroPuzzles => _hydroPuzzles.AsSpan(0, _hydroPuzzleCount);
    public ReadOnlySpan<int> ActiveIndices => _activeIndices.AsSpan(0, _activeCount);
    public int WaterfallEmitterCount => _waterfallEmitterCount;
    public int CliffWaterfallEmitterCount => _cliffWaterfallEmitterCount;
    public int ManaSeaBreachCount => _manaSeaBreachCount;
    public int HydroPuzzleCount => _hydroPuzzleCount;

    public int TotalWaterVolume
    {
        get
        {
            int vol = 0;
            for (int i = 0; i < _activeCount; i++)
            {
                int idx = _activeIndices[i];
                if (!_cells[idx].IsSolid)
                {
                    vol += _cells[idx].WaterDepth;
                }
            }
            return vol;
        }
    }

    /// <summary>
    /// Creates a simulator covering the bounding box of <paramref name="config"/> plus <paramref name="padding"/> voxels.
    /// </summary>
    public RadialFluidSimulator(in HollowSphereConfig config, int padding = 2)
        : this(
            config.SphereCenter,
            (int)MathF.Floor(config.SphereCenter.X - config.OuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Y - config.OuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Z - config.OuterRadius - padding),
            ComputeAxisSpan(config.SphereCenter.X, config.OuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Y, config.OuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Z, config.OuterRadius, padding),
            gravitySign: 1.0f)
    {
    }

    /// <summary>
    /// Creates a simulator covering the bounding box of a spherical portal planetoid <paramref name="config"/>
    /// with inward <see cref="PlanetoidConfig.GravitySign"/> (<c>-1.0f</c>).
    /// </summary>
    public RadialFluidSimulator(in PlanetoidConfig config, int padding = 2)
        : this(
            config.SphereCenter,
            (int)MathF.Floor(config.SphereCenter.X - config.EffectiveOuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Y - config.EffectiveOuterRadius - padding),
            (int)MathF.Floor(config.SphereCenter.Z - config.EffectiveOuterRadius - padding),
            ComputeAxisSpan(config.SphereCenter.X, config.EffectiveOuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Y, config.EffectiveOuterRadius, padding),
            ComputeAxisSpan(config.SphereCenter.Z, config.EffectiveOuterRadius, padding),
            gravitySign: config.GravitySign)
    {
    }

    /// <summary>
    /// Creates a simulator over an explicit world-space bounded 3D grid with configurable <paramref name="gravitySign"/>
    /// (<c>+1.0f</c> outward for Hollow Earth, <c>-1.0f</c> inward toward core for Spherical Portal Planets).
    /// </summary>
    public RadialFluidSimulator(
        Vector3 sphereCenter,
        int originX,
        int originY,
        int originZ,
        int sizeX,
        int sizeY,
        int sizeZ,
        float gravitySign = 1.0f)
    {
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeX), "Grid dimensions must be strictly positive.");
        }

        SphereCenter = sphereCenter;
        GravitySign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
        OriginX = originX;
        OriginY = originY;
        OriginZ = originZ;
        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;

        long totalLong = (long)sizeX * sizeY * sizeZ;
        if (totalLong <= 0 || totalLong > int.MaxValue / 2)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeX), "Grid cell count exceeds supported array capacity.");
        }

        TotalCellCount = (int)totalLong;
        _cells = new DfPressurizedFluidCell[TotalCellCount];
        _scratch = new DfPressurizedFluidCell[TotalCellCount];
        _gDirs = new Vector3[TotalCellCount];
        _radii = new float[TotalCellCount];
        _activeIndices = new int[TotalCellCount];
        _priorityIndices = new int[TotalCellCount];
        _stepBatch = new int[Math.Min(TotalCellCount, 4096)];
        _activeFlags = new byte[TotalCellCount];
        _priorityFlags = new byte[TotalCellCount];
        _batchStamp = new uint[TotalCellCount];

        PrecomputeRadialGeometry();
    }

    /// <summary>
    /// Recenters the bounded 3D fluid grid around <paramref name="worldCenter"/> when the player moves
    /// outside the inner comfort zone, preserving overlapping live fluid cells and syncing newly entered
    /// <see cref="VoxelWorld"/> terrain and lakes/rivers. Allocates 0 bytes.
    /// </summary>
    public bool RecenterIfNeeded(
        Vector3 worldCenter,
        IVoxelVolume world,
        Vector3? newSphereCenter = null,
        float newGravitySign = float.NaN,
        int recenterThresholdVoxels = 16)
    {
        ArgumentNullException.ThrowIfNull(world);

        int targetOx = (int)MathF.Floor(worldCenter.X) - (SizeX / 2);
        int targetOy = (int)MathF.Floor(worldCenter.Y) - (SizeY / 2);
        int targetOz = (int)MathF.Floor(worldCenter.Z) - (SizeZ / 2);

        bool centerChanged = newSphereCenter.HasValue && !newSphereCenter.Value.Equals(SphereCenter);
        float resolvedSign = float.IsFinite(newGravitySign) ? (newGravitySign < 0.0f ? -1.0f : 1.0f) : GravitySign;
        bool signChanged = MathF.Abs(resolvedSign - GravitySign) > 0.01f;

        if (!centerChanged && !signChanged &&
            Math.Abs(targetOx - OriginX) < recenterThresholdVoxels &&
            Math.Abs(targetOy - OriginY) < recenterThresholdVoxels &&
            Math.Abs(targetOz - OriginZ) < recenterThresholdVoxels)
        {
            return false;
        }

        // Snapshot current live grid into _scratch before shifting origin
        Array.Copy(_cells, _scratch, _cells.Length);
        int oldOx = OriginX;
        int oldOy = OriginY;
        int oldOz = OriginZ;

        if (newSphereCenter.HasValue)
        {
            SphereCenter = newSphereCenter.Value;
        }
        GravitySign = resolvedSign;
        OriginX = targetOx;
        OriginY = targetOy;
        OriginZ = targetOz;

        ResetGrid();
        PrecomputeRadialGeometry();

        for (int ly = 0; ly < SizeY; ly++)
        {
            int wy = OriginY + ly;
            int yBase = ly * SizeZ;
            int oldLy = wy - oldOy;
            bool inOldY = (uint)oldLy < (uint)SizeY;
            for (int lz = 0; lz < SizeZ; lz++)
            {
                int wz = OriginZ + lz;
                int rowBase = (yBase + lz) * SizeX;
                int oldLz = wz - oldOz;
                bool inOldYZ = inOldY && (uint)oldLz < (uint)SizeZ;
                for (int lx = 0; lx < SizeX; lx++)
                {
                    int wx = OriginX + lx;
                    int idx = rowBase + lx;
                    Voxel v = world.GetVoxel(wx, wy, wz);
                    ref var cell = ref _cells[idx];

                    if (v.IsSolid)
                    {
                        cell.IsSolid = true;
                        cell.VoxelMaterialId = (ushort)v.Material;
                        cell.MaterialId = DfPressurizedHydrologyEngine.MapMaterialIdToDfCode(v.Material);
                        cell.MudSilt = v.Sliders.MudSiltLevel;
                        continue;
                    }

                    byte depth = 0;
                    if (inOldYZ)
                    {
                        int oldLx = wx - oldOx;
                        if ((uint)oldLx < (uint)SizeX)
                        {
                            ref readonly var oldCell = ref _scratch[(oldLy * SizeZ + oldLz) * SizeX + oldLx];
                            if (!oldCell.IsSolid && oldCell.WaterDepth > 0)
                            {
                                depth = oldCell.WaterDepth;
                                cell.FlowVelocityX = oldCell.FlowVelocityX;
                                cell.FlowVelocityY = oldCell.FlowVelocityY;
                                cell.FlowVelocityZ = oldCell.FlowVelocityZ;
                                cell.SuspendedSilt = oldCell.SuspendedSilt;
                            }
                        }
                    }

                    if (depth == 0 && v.IsFluid && v.FluidVolume > 0)
                    {
                        depth = v.FluidDepth1To7;
                    }

                    if (depth > 0)
                    {
                        cell.WaterDepth = depth;
                        EnsureActive(idx);
                    }
                }
            }
        }

        WakeExposedFluidCells();
        return true;
    }

    private static int ComputeAxisSpan(float centerAxis, float outerRadius, int padding)
    {
        int min = (int)MathF.Floor(centerAxis - outerRadius - padding);
        int max = (int)MathF.Ceiling(centerAxis + outerRadius + padding);
        return Math.Max(1, max - min + 1);
    }

    private void PrecomputeRadialGeometry()
    {
        for (int ly = 0; ly < SizeY; ly++)
        {
            float wy = OriginY + ly + 0.5f;
            int yBase = ly * SizeZ;
            for (int lz = 0; lz < SizeZ; lz++)
            {
                float wz = OriginZ + lz + 0.5f;
                int rowBase = (yBase + lz) * SizeX;
                for (int lx = 0; lx < SizeX; lx++)
                {
                    float wx = OriginX + lx + 0.5f;
                    Vector3 cellWorldPos = new(wx, wy, wz);
                    Vector3 offset = cellWorldPos - SphereCenter;
                    float lenSq = offset.LengthSquared();
                    float radius = lenSq > 1e-8f ? MathF.Sqrt(lenSq) : 0.0f;
                    Vector3 gDir = (radius > 1e-4f ? offset / radius : Vector3.UnitX) * GravitySign;

                    int idx = rowBase + lx;
                    _gDirs[idx] = gDir;
                    _radii[idx] = radius;
                }
            }
        }
    }

    /// <summary>
    /// Computes radial gravity direction <c>gravitySign * normalize(cellWorldPos - sphereCenter)</c>.
    /// Uses a neutral <c>+X/-X</c> fallback strictly at the sphere center singularity (zero <c>+Y/-Y</c> bias).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeRadialGravityDirection(
        Vector3 cellWorldPos,
        Vector3 sphereCenter,
        float gravitySign = 1.0f)
    {
        float sign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
        Vector3 offset = cellWorldPos - sphereCenter;
        float lenSq = offset.LengthSquared();
        return (lenSq > 1e-8f ? offset / MathF.Sqrt(lenSq) : Vector3.UnitX) * sign;
    }

    /// <summary>
    /// Ranks the 6 cardinal neighbors (0:+X, 1:-X, 2:+Y, 3:-Y, 4:+Z, 5:-Z) in descending order
    /// of <c>dot(neighborDir, gDir)</c> using a 6-element stack sort (0 bytes allocated).
    /// </summary>
    public static void RankCardinalNeighbors(
        Vector3 gDir,
        Span<int> rankedDirs,
        Span<float> rankedDots,
        int tieRotation = 0)
    {
        rankedDirs[0] = 0; rankedDots[0] = gDir.X;
        rankedDirs[1] = 1; rankedDots[1] = -gDir.X;
        rankedDirs[2] = 2; rankedDots[2] = gDir.Y;
        rankedDirs[3] = 3; rankedDots[3] = -gDir.Y;
        rankedDirs[4] = 4; rankedDots[4] = gDir.Z;
        rankedDirs[5] = 5; rankedDots[5] = -gDir.Z;

        // Deterministic insertion sort by dot descending; rotate tie-breaking cleanly on equal dots.
        for (int i = 1; i < 6; i++)
        {
            int keyDir = rankedDirs[i];
            float keyDot = rankedDots[i];
            int keyTie = (keyDir + tieRotation) % 6;
            if (keyTie < 0) keyTie += 6;

            int j = i - 1;
            while (j >= 0)
            {
                float jDot = rankedDots[j];
                bool swap = keyDot > jDot + 1e-5f;
                if (!swap && MathF.Abs(keyDot - jDot) <= 1e-5f)
                {
                    int jTie = (rankedDirs[j] + tieRotation) % 6;
                    if (jTie < 0) jTie += 6;
                    swap = keyTie < jTie;
                }

                if (!swap)
                {
                    break;
                }

                rankedDirs[j + 1] = rankedDirs[j];
                rankedDots[j + 1] = rankedDots[j];
                j--;
            }

            rankedDirs[j + 1] = keyDir;
            rankedDots[j + 1] = keyDot;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int worldX, int worldY, int worldZ)
    {
        int lx = worldX - OriginX;
        int ly = worldY - OriginY;
        int lz = worldZ - OriginZ;
        return (uint)lx < (uint)SizeX && (uint)ly < (uint)SizeY && (uint)lz < (uint)SizeZ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int worldX, int worldY, int worldZ)
    {
        int lx = worldX - OriginX;
        int ly = worldY - OriginY;
        int lz = worldZ - OriginZ;
        return (ly * SizeZ + lz) * SizeX + lx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetLocalIndex(int lx, int ly, int lz) => (ly * SizeZ + lz) * SizeX + lx;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DecodeLocalCoords(int idx, out int lx, out int ly, out int lz)
    {
        int plane = SizeX * SizeZ;
        ly = idx / plane;
        int rem = idx - (ly * plane);
        lz = rem / SizeX;
        lx = rem - (lz * SizeX);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 GetGravityDirection(int worldX, int worldY, int worldZ)
    {
        if (!InBounds(worldX, worldY, worldZ))
        {
            return ComputeRadialGravityDirection(
                new Vector3(worldX + 0.5f, worldY + 0.5f, worldZ + 0.5f),
                SphereCenter,
                GravitySign);
        }
        return _gDirs[GetIndex(worldX, worldY, worldZ)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetRadialDistance(int worldX, int worldY, int worldZ)
    {
        if (!InBounds(worldX, worldY, worldZ))
        {
            return (new Vector3(worldX + 0.5f, worldY + 0.5f, worldZ + 0.5f) - SphereCenter).Length();
        }
        return _radii[GetIndex(worldX, worldY, worldZ)];
    }

    public ref DfPressurizedFluidCell GetCell(int worldX, int worldY, int worldZ) =>
        ref _cells[GetIndex(worldX, worldY, worldZ)];

    public bool TryGetCellSample(int worldX, int worldY, int worldZ, out DfPressurizedFluidCell cell)
    {
        if (!InBounds(worldX, worldY, worldZ))
        {
            cell = default;
            return false;
        }
        cell = _cells[GetIndex(worldX, worldY, worldZ)];
        return true;
    }

    /// <summary>
    /// Reads an active fluid cell by its slot in <see cref="ActiveIndices"/> (<c>0..ActiveCellCount - 1</c>)
    /// without scanning surrounding 3D blocks. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetActiveCellBySlot(
        int activeSlot,
        out int worldX,
        out int worldY,
        out int worldZ,
        out DfPressurizedFluidCell cell)
    {
        if ((uint)activeSlot >= (uint)_activeCount)
        {
            worldX = 0;
            worldY = 0;
            worldZ = 0;
            cell = default;
            return false;
        }

        int idx = _activeIndices[activeSlot];
        DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
        worldX = OriginX + lx;
        worldY = OriginY + ly;
        worldZ = OriginZ + lz;
        cell = _cells[idx];
        return !cell.IsSolid && cell.WaterDepth > 0;
    }

    /// <summary>
    /// Collects active fluid cells by iterating <see cref="ActiveIndices"/> directly (0-byte steady-state GC)
    /// rather than scanning 3D blocks. When <paramref name="maxRadiusMeters"/> is positive, only cells within
    /// <paramref name="maxRadiusMeters"/> of <paramref name="center"/> are returned.
    /// </summary>
    public int CollectActiveFluidCells(
        Vector3 center,
        float maxRadiusMeters,
        Span<RadialActiveFluidCellSample> destination)
    {
        if (destination.IsEmpty || _activeCount == 0)
        {
            return 0;
        }

        bool filterRadius = float.IsFinite(maxRadiusMeters) && maxRadiusMeters > 0.0f;
        float maxDistSq = filterRadius ? maxRadiusMeters * maxRadiusMeters : float.PositiveInfinity;
        int written = 0;

        for (int i = 0; i < _activeCount && written < destination.Length; i++)
        {
            int idx = _activeIndices[i];
            ref readonly var cell = ref _cells[idx];
            if (cell.IsSolid || cell.WaterDepth == 0)
            {
                continue;
            }

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            int wx = OriginX + lx;
            int wy = OriginY + ly;
            int wz = OriginZ + lz;

            if (filterRadius)
            {
                float dx = (wx + 0.5f) - center.X;
                float dy = (wy + 0.5f) - center.Y;
                float dz = (wz + 0.5f) - center.Z;
                if (((dx * dx) + (dy * dy) + (dz * dz)) > maxDistSq)
                {
                    continue;
                }
            }

            destination[written++] = new RadialActiveFluidCellSample(
                wx,
                wy,
                wz,
                cell.WaterDepth,
                cell.MudSilt,
                cell.IsConfined,
                cell.PressureHeadKPa);
        }

        return written;
    }

    /// <summary>
    /// Collects all active fluid cells by iterating <see cref="ActiveIndices"/> directly with 0-byte GC.
    /// </summary>
    public int CollectActiveFluidCells(Span<RadialActiveFluidCellSample> destination) =>
        CollectActiveFluidCells(Vector3.Zero, 0.0f, destination);

    public void ResetGrid()
    {
        Array.Clear(_cells, 0, _cells.Length);
        Array.Clear(_scratch, 0, _scratch.Length);
        Array.Clear(_activeFlags, 0, _activeFlags.Length);
        Array.Clear(_priorityFlags, 0, _priorityFlags.Length);
        Array.Clear(_batchStamp, 0, _batchStamp.Length);
        _activeCount = 0;
        _activeRingCursor = 0;
        _priorityHead = 0;
        _priorityTail = 0;
        _priorityCount = 0;
        _currentBatchStamp = 0;
        _breachCount = 0;
        LastTickProcessedCells = 0;
        MaxPressureHeadObserved = 0.0f;
    }

    public int DrainBreachEvents(Span<DfHydrologyBreachEvent> destination)
    {
        int count = Math.Min(_breachCount, destination.Length);
        for (int i = 0; i < count; i++)
        {
            destination[i] = _breachBuffer[i];
        }
        _breachCount = 0;
        return count;
    }

    public int DrainManaSeaBreachSurgeEvents(Span<OuterManaSeaBreachSurgeEvent> destination)
    {
        int count = Math.Min(_manaSeaSurgeEventCount, destination.Length);
        for (int i = 0; i < count; i++)
        {
            destination[i] = _manaSeaSurgeEvents[i];
        }
        _manaSeaSurgeEventCount = 0;
        return count;
    }

    public void ClearWaterfallEmitters() => _waterfallEmitterCount = 0;
    public void ClearCliffWaterfallEmitters() => _cliffWaterfallEmitterCount = 0;
    public void ClearManaSeaBreaches() { _manaSeaBreachCount = 0; _manaSeaSurgeEventCount = 0; }
    public void ClearHydroPuzzles() => _hydroPuzzleCount = 0;

    public int RegisterWaterfallEmitter(in RadialPlanetoidWaterfallEmitter emitter)
    {
        if (_waterfallEmitterCount >= MaxWaterfallEmitters) return -1;
        int idx = _waterfallEmitterCount++;
        _waterfallEmitters[idx] = emitter;
        if (_waterfallEmitters[idx].Id == 0) _waterfallEmitters[idx].Id = idx + 1;
        return idx;
    }

    public int RegisterCliffWaterfallEmitter(in RadialCliffWaterfallEmitter emitter)
    {
        if (_cliffWaterfallEmitterCount >= MaxCliffWaterfallEmitters) return -1;
        int idx = _cliffWaterfallEmitterCount++;
        _cliffWaterfallEmitters[idx] = emitter;
        if (_cliffWaterfallEmitters[idx].Id == 0) _cliffWaterfallEmitters[idx].Id = idx + 1;
        return idx;
    }

    /// <summary>
    /// Discovers cliff/arch waterfall anchors from <paramref name="config"/> and registers them
    /// as continuous plunge-pool fluid emitters. Allocates 0 bytes.
    /// </summary>
    public int RegisterCliffWaterfallAnchors(in HollowSphereConfig config, bool clearExisting = true)
    {
        if (clearExisting)
        {
            ClearCliffWaterfallEmitters();
        }

        Span<HollowWaterfallAnchor> anchors = stackalloc HollowWaterfallAnchor[96];
        int count = HollowSphereGenerator.GenerateWaterfallAnchors(in config, anchors);
        int registered = 0;

        for (int i = 0; i < count; i++)
        {
            ref readonly var wf = ref anchors[i];
            Vector3 up = wf.UpDirection.LengthSquared() > 1e-6f ? Vector3.Normalize(wf.UpDirection) : Vector3.UnitY;
            Vector3 fwd = wf.ForwardDirection - (up * Vector3.Dot(wf.ForwardDirection, up));
            fwd = fwd.LengthSquared() > 1e-6f ? Vector3.Normalize(fwd) : Vector3.UnitZ;

            float wideW = MathF.Max(8.5f, wf.WidthMeters * 2.4f);
            float tallDrop = wf.DropHeightMeters * 1.4f;
            Vector3 plungeGuess = wf.TopPosition - (up * tallDrop) + (fwd * 1.65f);
            Vector3 offset = plungeGuess - config.SphereCenter;
            Vector3 plungeDir = offset.LengthSquared() > 1e-6f ? Vector3.Normalize(offset) : -up;
            float shellR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, plungeDir);
            Vector3 plungePos = config.SphereCenter + (plungeDir * MathF.Max(4.0f, shellR - 0.55f));

            var emitter = new RadialCliffWaterfallEmitter
            {
                Id = _cliffWaterfallEmitterCount + 1,
                SourcePosition = wf.TopPosition,
                RadialOutwardDir = plungeDir,
                PlungeTargetPosition = plungePos,
                WidthMeters = wideW,
                DropDistanceMeters = tallDrop,
                FlowRateLitersPerSec = Math.Clamp(wideW * 16.0f + tallDrop * 2.5f, 120.0f, 480.0f),
                PlumePhase = (i * 0.73f) % (MathF.PI * 2.0f),
                Active = 1,
                InjectsIntoFluidGrid = 1
            };
            if (RegisterCliffWaterfallEmitter(in emitter) >= 0)
            {
                registered++;
            }
        }

        return registered;
    }

    public int RegisterManaSeaBreach(in OuterManaSeaBreachState breach)
    {
        if (_manaSeaBreachCount >= MaxManaSeaBreaches) return -1;
        int idx = _manaSeaBreachCount++;
        _manaSeaBreaches[idx] = breach;
        if (_manaSeaBreaches[idx].Id == 0) _manaSeaBreaches[idx].Id = idx + 1;
        return idx;
    }

    public int RegisterHydroPuzzleNode(in AbyssalHydroPuzzleNode node)
    {
        if (_hydroPuzzleCount >= MaxHydroPuzzles) return -1;
        int idx = _hydroPuzzleCount++;
        _hydroPuzzles[idx] = node;
        if (_hydroPuzzles[idx].Id == 0) _hydroPuzzles[idx].Id = idx + 1;
        return idx;
    }

    public bool TriggerManaSeaBreach(int breachIndex, ulong microTickIndex, float surgeIntensity = 1.0f, ulong durationTicks = 600UL)
    {
        if ((uint)breachIndex >= (uint)_manaSeaBreachCount) return false;
        ref var b = ref _manaSeaBreaches[breachIndex];
        b.IsActive = 1;
        b.SealedBySluice = 0;
        b.TriggeredTick = microTickIndex;
        b.DurationTicks = Math.Max(60UL, durationTicks);
        b.SurgeIntensity01 = Math.Clamp(float.IsFinite(surgeIntensity) ? surgeIntensity : 1.0f, 0.1f, 1.0f);
        float baseHeadKPa = (FluidDensityKgM3 * GravityMs2 * 40.0f) / 1000.0f;
        b.PressureHeadKPa = baseHeadKPa * b.SurgeIntensity01;

        if (_manaSeaSurgeEventCount < _manaSeaSurgeEvents.Length)
        {
            _manaSeaSurgeEvents[_manaSeaSurgeEventCount++] = new OuterManaSeaBreachSurgeEvent(
                b.Id, b.BreachPosition, b.InwardJetDirection, b.PressureHeadKPa, microTickIndex);
        }
        return true;
    }

    public bool SealManaSeaBreach(int breachIndex)
    {
        if ((uint)breachIndex >= (uint)_manaSeaBreachCount) return false;
        ref var b = ref _manaSeaBreaches[breachIndex];
        b.SealedBySluice = 1;
        b.IsActive = 0;
        b.SurgeIntensity01 = 0.0f;
        b.PressureHeadKPa = 0.0f;
        return true;
    }

    public bool TryPressurizeHydroPuzzle(int puzzleIndex, float injectedPressureKPa)
    {
        if ((uint)puzzleIndex >= (uint)_hydroPuzzleCount) return false;
        if (!float.IsFinite(injectedPressureKPa) || injectedPressureKPa <= 0.0f) return false;
        ref var node = ref _hydroPuzzles[puzzleIndex];
        node.InjectedPressureBoostKPa = MathF.Min(250.0f, node.InjectedPressureBoostKPa + injectedPressureKPa);
        return true;
    }

    /// <summary>
    /// Advances Planetoid Waterfall emitters, Outer Mana Sea Breaches, and Abyssal Pressure Hydro-Puzzles
    /// at fixed 60Hz with 0-byte steady-state GC allocation.
    /// </summary>
    public void StepEmittersBreachesAndPuzzles(ulong microTickIndex, Vector3 playerPosition, bool playerGrounded)
    {
        StepWaterfallEmitters(microTickIndex);
        StepManaSeaBreaches(microTickIndex);
        StepHydroPuzzles(microTickIndex, playerPosition, playerGrounded);
    }

    private void StepWaterfallEmitters(ulong microTickIndex)
    {
        for (int i = 0; i < _waterfallEmitterCount; i++)
        {
            ref var wf = ref _waterfallEmitters[i];
            if (wf.Active == 0) continue;

            wf.PlumePhase = (wf.PlumePhase + (FixedDt * 2.8f)) % (MathF.PI * 2.0f);

            if (wf.InjectsIntoFluidGrid != 0 && (microTickIndex % 6UL) == (ulong)(i % 6))
            {
                InjectWaterfallPlungePool(
                    wf.FlowTargetPosition,
                    wf.RadialOutwardDir,
                    wf.WidthMeters,
                    wf.FlowRateLitersPerSec);
            }
        }

        for (int i = 0; i < _cliffWaterfallEmitterCount; i++)
        {
            ref var wf = ref _cliffWaterfallEmitters[i];
            if (wf.Active == 0) continue;

            wf.PlumePhase = (wf.PlumePhase + (FixedDt * 2.8f)) % (MathF.PI * 2.0f);

            if (wf.InjectsIntoFluidGrid != 0 && (microTickIndex % 6UL) == (ulong)(i % 6))
            {
                InjectWaterfallPlungePool(
                    wf.PlungeTargetPosition,
                    wf.RadialOutwardDir,
                    wf.WidthMeters,
                    wf.FlowRateLitersPerSec);
            }
        }

        if ((_waterfallEmitterCount > 0 || _cliffWaterfallEmitterCount > 0) && microTickIndex > 0UL)
        {
            StepWaterfallPlungeDrain(microTickIndex);
        }
    }

    private void InjectWaterfallPlungePool(
        Vector3 targetPos,
        Vector3 radialOutwardDir,
        float widthMeters,
        float flowRateLitersPerSec)
    {
        Vector3 outDir = radialOutwardDir.LengthSquared() > 1e-6f
            ? Vector3.Normalize(radialOutwardDir)
            : -Vector3.UnitY;

        int tx = (int)MathF.Floor(targetPos.X);
        int ty = (int)MathF.Floor(targetPos.Y);
        int tz = (int)MathF.Floor(targetPos.Z);
        if (!InBounds(tx, ty, tz))
        {
            return;
        }

        // If the exact plunge target sits inside solid shell rock, step radially inward up to 3 voxels
        // to locate the open basin air/water cell directly above the plunge floor.
        int centerIdx = GetIndex(tx, ty, tz);
        if (_cells[centerIdx].IsSolid)
        {
            bool foundOpen = false;
            for (int step = 1; step <= 3; step++)
            {
                int ix = (int)MathF.Floor(targetPos.X - (outDir.X * step));
                int iy = (int)MathF.Floor(targetPos.Y - (outDir.Y * step));
                int iz = (int)MathF.Floor(targetPos.Z - (outDir.Z * step));
                if (!InBounds(ix, iy, iz)) continue;
                int probeIdx = GetIndex(ix, iy, iz);
                if (!_cells[probeIdx].IsSolid)
                {
                    tx = ix;
                    ty = iy;
                    tz = iz;
                    centerIdx = probeIdx;
                    foundOpen = true;
                    break;
                }
            }
            if (!foundOpen)
            {
                return;
            }
        }

        float impactSpeed = Math.Clamp(6.5f + (flowRateLitersPerSec * 0.01f), 7.5f, 12.0f);
        ref var centerCell = ref _cells[centerIdx];
        if (!centerCell.IsSolid && centerCell.WaterDepth < 6)
        {
            centerCell.WaterDepth = (byte)Math.Min(6, centerCell.WaterDepth + 2);
            Vector3 flow = outDir * impactSpeed;
            centerCell.FlowVelocityX = flow.X;
            centerCell.FlowVelocityY = flow.Y;
            centerCell.FlowVelocityZ = flow.Z;
            EnsureActive(centerIdx);
        }

        // Inject surrounding plunge-pool basin ring scaled by waterfall width (0-byte stack math)
        Vector3 refAxis = MathF.Abs(outDir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 tanA = Vector3.Normalize(Vector3.Cross(refAxis, outDir));
        Vector3 tanB = Vector3.Cross(outDir, tanA);
        int poolRadius = Math.Clamp((int)MathF.Round(widthMeters * 0.18f), 1, 2);
        int maxRingSq = (poolRadius * poolRadius) + 1;

        for (int da = -poolRadius; da <= poolRadius; da++)
        {
            for (int db = -poolRadius; db <= poolRadius; db++)
            {
                if (da == 0 && db == 0) continue;
                if ((da * da) + (db * db) > maxRingSq) continue;

                float fx = (tx + 0.5f) + (tanA.X * da) + (tanB.X * db);
                float fy = (ty + 0.5f) + (tanA.Y * da) + (tanB.Y * db);
                float fz = (tz + 0.5f) + (tanA.Z * da) + (tanB.Z * db);
                int px = (int)MathF.Floor(fx);
                int py = (int)MathF.Floor(fy);
                int pz = (int)MathF.Floor(fz);
                if (!InBounds(px, py, pz)) continue;

                int pIdx = GetIndex(px, py, pz);
                if (_cells[pIdx].IsSolid)
                {
                    int ix = (int)MathF.Floor(fx - outDir.X);
                    int iy = (int)MathF.Floor(fy - outDir.Y);
                    int iz = (int)MathF.Floor(fz - outDir.Z);
                    if (!InBounds(ix, iy, iz)) continue;
                    pIdx = GetIndex(ix, iy, iz);
                }

                ref var ringCell = ref _cells[pIdx];
                if (!ringCell.IsSolid && ringCell.WaterDepth < 4)
                {
                    ringCell.WaterDepth = (byte)Math.Min(4, ringCell.WaterDepth + 1);
                    Vector3 splashTan = Vector3.Normalize((tanA * da) + (tanB * db));
                    Vector3 splashVel = (outDir * 0.35f + splashTan * 0.65f) * 4.5f;
                    ringCell.FlowVelocityX = splashVel.X;
                    ringCell.FlowVelocityY = splashVel.Y;
                    ringCell.FlowVelocityZ = splashVel.Z;
                    EnsureActive(pIdx);
                }
            }
        }
    }

    private void StepWaterfallPlungeDrain(ulong microTickIndex)
    {
        if (_activeCount == 0)
        {
            _drainCursor = 0;
            return;
        }

        int activeBudget = Math.Max(64, MaxActiveCellsPerTick);
        bool highFill = _activeCount > (activeBudget / 2);
        bool overCapacity = _activeCount >= activeBudget;
        int drainCadence = overCapacity ? 3 : (highFill ? 6 : 18);

        int scanCount = Math.Min(_activeCount, 256);
        if (_drainCursor >= _activeCount)
        {
            _drainCursor = 0;
        }

        for (int s = 0; s < scanCount; s++)
        {
            int idx = _activeIndices[_drainCursor];
            _drainCursor++;
            if (_drainCursor >= _activeCount)
            {
                _drainCursor = 0;
            }

            ref var cell = ref _cells[idx];
            if (cell.IsSolid || cell.WaterDepth == 0) continue;
            if (cell.IsConfined && cell.PressureHeadKPa > 12.0f && !overCapacity) continue;

            if (((microTickIndex + (ulong)idx) % (ulong)drainCadence) != 0UL)
            {
                continue;
            }

            // Evaporate thin outer runoff films or drain excess depth when plunge pools approach capacity
            bool thinRunoffFilm = cell.WaterDepth <= 2 && cell.PressureHeadKPa < 2.5f;
            bool excessPoolOverflow = highFill && cell.WaterDepth >= 5 && !cell.IsConfined;
            if (overCapacity || thinRunoffFilm || excessPoolOverflow)
            {
                cell.WaterDepth--;
            }
        }
    }

    private void StepManaSeaBreaches(ulong microTickIndex)
    {
        float maxManaSeaHeadKPa = (FluidDensityKgM3 * GravityMs2 * 40.0f) / 1000.0f;

        for (int i = 0; i < _manaSeaBreachCount; i++)
        {
            ref var b = ref _manaSeaBreaches[i];
            if (b.SealedBySluice != 0 || b.IsActive == 0)
            {
                b.SurgeIntensity01 = MathF.Max(0.0f, b.SurgeIntensity01 - (FixedDt * 1.5f));
                b.PressureHeadKPa = maxManaSeaHeadKPa * b.SurgeIntensity01;
                continue;
            }

            if (b.DurationTicks > 0 && microTickIndex > b.TriggeredTick + b.DurationTicks)
            {
                b.SurgeIntensity01 = MathF.Max(0.0f, b.SurgeIntensity01 - (FixedDt * 0.45f));
                if (b.SurgeIntensity01 <= 0.01f)
                {
                    b.IsActive = 0;
                    b.SurgeIntensity01 = 0.0f;
                    b.PressureHeadKPa = 0.0f;
                    continue;
                }
            }

            float pulse = 0.88f + 0.12f * MathF.Sin((microTickIndex * FixedDt * 4.5f) + (i * 1.3f));
            b.PressureHeadKPa = maxManaSeaHeadKPa * b.SurgeIntensity01 * pulse;

            if ((microTickIndex % 15UL) == (ulong)(i % 15) && _manaSeaSurgeEventCount < _manaSeaSurgeEvents.Length)
            {
                _manaSeaSurgeEvents[_manaSeaSurgeEventCount++] = new OuterManaSeaBreachSurgeEvent(
                    b.Id, b.BreachPosition, b.InwardJetDirection, b.PressureHeadKPa, microTickIndex);
            }

            if ((microTickIndex % 4UL) == (ulong)(i % 4))
            {
                Vector3 injectPt = b.BreachPosition + (b.InwardJetDirection * 2.0f);
                int bx = (int)MathF.Floor(injectPt.X);
                int by = (int)MathF.Floor(injectPt.Y);
                int bz = (int)MathF.Floor(injectPt.Z);
                if (InBounds(bx, by, bz))
                {
                    int idx = GetIndex(bx, by, bz);
                    ref var cell = ref _cells[idx];
                    if (!cell.IsSolid && cell.WaterDepth < 7)
                    {
                        cell.WaterDepth = 7;
                        cell.PressureHeadKPa = MathF.Max(cell.PressureHeadKPa, b.PressureHeadKPa);
                        Vector3 jetVel = b.InwardJetDirection * (14.0f * b.SurgeIntensity01);
                        cell.FlowVelocityX = jetVel.X;
                        cell.FlowVelocityY = jetVel.Y;
                        cell.FlowVelocityZ = jetVel.Z;
                        EnsureActive(idx);
                    }
                }
            }
        }
    }

    private void StepHydroPuzzles(ulong microTickIndex, Vector3 playerPosition, bool playerGrounded)
    {
        float unitVoxelPressureKPa = (FluidDensityKgM3 * GravityMs2 * 1.0f) / 1000.0f;

        for (int i = 0; i < _hydroPuzzleCount; i++)
        {
            ref var node = ref _hydroPuzzles[i];

            float fluidPressureKPa = 0.0f;
            int px = (int)MathF.Floor(node.PlatePosition.X);
            int py = (int)MathF.Floor(node.PlatePosition.Y);
            int pz = (int)MathF.Floor(node.PlatePosition.Z);
            if (InBounds(px, py, pz))
            {
                ref readonly var plateCell = ref _cells[GetIndex(px, py, pz)];
                fluidPressureKPa = plateCell.PressureHeadKPa;
                if (plateCell.WaterDepth > 0)
                {
                    fluidPressureKPa = MathF.Max(fluidPressureKPa, (plateCell.WaterDepth / 7.0f) * unitVoxelPressureKPa * 2.5f);
                }

                for (int d = 0; d < 6; d++)
                {
                    int nx = px + DirX[d];
                    int ny = py + DirY[d];
                    int nz = pz + DirZ[d];
                    if (InBounds(nx, ny, nz))
                    {
                        ref readonly var nCell = ref _cells[GetIndex(nx, ny, nz)];
                        if (!nCell.IsSolid && nCell.WaterDepth > 0)
                        {
                            fluidPressureKPa = MathF.Max(fluidPressureKPa, nCell.PressureHeadKPa + ((nCell.WaterDepth / 7.0f) * unitVoxelPressureKPa));
                        }
                    }
                }
            }

            float playerWeightKPa = 0.0f;
            if (playerGrounded && Vector3.DistanceSquared(playerPosition, node.PlatePosition) <= (2.2f * 2.2f))
            {
                playerWeightKPa = 6.5f;
            }

            node.CurrentPressureKPa = fluidPressureKPa + playerWeightKPa + node.InjectedPressureBoostKPa;
            if (node.InjectedPressureBoostKPa > 0.0f)
            {
                node.InjectedPressureBoostKPa = MathF.Max(0.0f, node.InjectedPressureBoostKPa - (FixedDt * 1.2f));
            }

            bool metPressure = node.CurrentPressureKPa >= MathF.Max(1.0f, node.RequiredPressureKPa);
            node.IsPressurized = metPressure ? (byte)1 : (byte)0;

            float targetDepress = Math.Clamp(node.CurrentPressureKPa / MathF.Max(1.0f, node.RequiredPressureKPa), 0.0f, 1.0f);
            node.PlateDepress01 += (targetDepress - node.PlateDepress01) * Math.Clamp(FixedDt * 8.0f, 0.0f, 1.0f);

            if (metPressure)
            {
                node.IsUnlocked = 1;
            }
            else if (node.LatchUnlocked == 0)
            {
                node.IsUnlocked = 0;
            }

            float targetOpen = node.IsUnlocked != 0 ? 1.0f : 0.0f;
            node.GateOpenProgress01 += (targetOpen - node.GateOpenProgress01) * Math.Clamp(FixedDt * 2.5f, 0.0f, 1.0f);

            if (node.IsUnlocked != 0)
            {
                if ((uint)node.LinkedBreachIndex < (uint)_manaSeaBreachCount && _manaSeaBreaches[node.LinkedBreachIndex].IsActive != 0)
                {
                    SealManaSeaBreach(node.LinkedBreachIndex);
                }

                if ((microTickIndex % 5UL) == (ulong)(i % 5))
                {
                    int gx = (int)MathF.Floor(node.SluiceGatePosition.X);
                    int gy = (int)MathF.Floor(node.SluiceGatePosition.Y);
                    int gz = (int)MathF.Floor(node.SluiceGatePosition.Z);
                    if (InBounds(gx, gy, gz))
                    {
                        int gIdx = GetIndex(gx, gy, gz);
                        ref var gateCell = ref _cells[gIdx];
                        if (!gateCell.IsSolid && gateCell.WaterDepth < 6)
                        {
                            gateCell.WaterDepth = 6;
                            gateCell.PressureHeadKPa = MathF.Max(gateCell.PressureHeadKPa, node.RequiredPressureKPa);
                            Vector3 flow = node.FlowDirection * 6.5f;
                            gateCell.FlowVelocityX = flow.X;
                            gateCell.FlowVelocityY = flow.Y;
                            gateCell.FlowVelocityZ = flow.Z;
                            EnsureActive(gIdx);
                        }
                    }
                }
            }
        }
    }

    public void SetSolid(int worldX, int worldY, int worldZ, MaterialId voxelMaterial)
    {
        if (!InBounds(worldX, worldY, worldZ)) return;
        int idx = GetIndex(worldX, worldY, worldZ);
        ref var cell = ref _cells[idx];
        cell.IsSolid = true;
        cell.IsBreached = false;
        cell.IsConfined = false;
        cell.MaterialId = DfPressurizedHydrologyEngine.MapMaterialIdToDfCode(voxelMaterial);
        cell.VoxelMaterialId = (ushort)voxelMaterial;
        cell.WaterDepth = 0;
        cell.SuspendedSilt = 0;
        cell.PressureHeadKPa = 0.0f;
        cell.FlowVelocityX = 0.0f;
        cell.FlowVelocityY = 0.0f;
        cell.FlowVelocityZ = 0.0f;
    }

    public void SetAir(int worldX, int worldY, int worldZ)
    {
        if (!InBounds(worldX, worldY, worldZ)) return;
        int idx = GetIndex(worldX, worldY, worldZ);
        ref var cell = ref _cells[idx];
        cell.IsSolid = false;
        cell.IsBreached = false;
        cell.IsConfined = false;
        cell.MaterialId = DfMaterialManifest.MatNone;
        cell.VoxelMaterialId = 0;
        cell.WaterDepth = 0;
        cell.SuspendedSilt = 0;
        cell.PressureHeadKPa = 0.0f;
        cell.StructuralStressKPa = 0.0f;
        cell.FlowVelocityX = 0.0f;
        cell.FlowVelocityY = 0.0f;
        cell.FlowVelocityZ = 0.0f;
        DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
        WakeNeighborFluidCells(lx, ly, lz);
    }

    public void AddWater(int worldX, int worldY, int worldZ, byte depth)
    {
        if (!InBounds(worldX, worldY, worldZ)) return;
        int idx = GetIndex(worldX, worldY, worldZ);
        ref var cell = ref _cells[idx];
        if (!cell.IsSolid)
        {
            cell.WaterDepth = (byte)Math.Clamp(cell.WaterDepth + depth, 0, 7);
            if (cell.WaterDepth > 0)
            {
                EnsurePriority(idx);
                DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
                WakeNeighborFluidCells(lx, ly, lz);
            }
        }
    }

    public void SetWaterDepth(int worldX, int worldY, int worldZ, byte depth)
    {
        if (!InBounds(worldX, worldY, worldZ)) return;
        int idx = GetIndex(worldX, worldY, worldZ);
        ref var cell = ref _cells[idx];
        if (!cell.IsSolid)
        {
            cell.WaterDepth = (byte)Math.Clamp((int)depth, 0, 7);
            if (cell.WaterDepth > 0)
            {
                EnsurePriority(idx);
                DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
                WakeNeighborFluidCells(lx, ly, lz);
            }
            else
            {
                DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
                WakeNeighborFluidCells(lx, ly, lz);
            }
        }
    }

    public void SetMudSilt(int worldX, int worldY, int worldZ, byte siltLevel03)
    {
        if (!InBounds(worldX, worldY, worldZ)) return;
        int idx = GetIndex(worldX, worldY, worldZ);
        _cells[idx].MudSilt = (byte)Math.Clamp((int)siltLevel03, 0, 3);
    }

    /// <summary>
    /// Synchronizes solid occupancy, materials, fluid depth, and mud silt from <paramref name="world"/>
    /// across the simulator's bounded 3D region.
    /// </summary>
    public void SyncFromVoxelWorld(IVoxelVolume world)
    {
        ArgumentNullException.ThrowIfNull(world);
        ResetGrid();

        for (int ly = 0; ly < SizeY; ly++)
        {
            int wy = OriginY + ly;
            int yBase = ly * SizeZ;
            for (int lz = 0; lz < SizeZ; lz++)
            {
                int wz = OriginZ + lz;
                int rowBase = (yBase + lz) * SizeX;
                for (int lx = 0; lx < SizeX; lx++)
                {
                    int wx = OriginX + lx;
                    int idx = rowBase + lx;
                    Voxel v = world.GetVoxel(wx, wy, wz);
                    ref var cell = ref _cells[idx];

                    if (v.IsSolid)
                    {
                        cell.IsSolid = true;
                        cell.VoxelMaterialId = (ushort)v.Material;
                        cell.MaterialId = DfPressurizedHydrologyEngine.MapMaterialIdToDfCode(v.Material);
                        cell.MudSilt = v.Sliders.MudSiltLevel;
                    }
                    else if (v.IsFluid && v.FluidVolume > 0)
                    {
                        cell.WaterDepth = v.FluidDepth1To7;
                        EnsureActive(idx);
                    }
                }
            }
        }

        WakeExposedFluidCells();
    }

    /// <summary>
    /// Synchronizes a single 16x16x16 chunk from <paramref name="world"/> into the bounded fluid grid
    /// and wakes any fluid cells exposed across the chunk interior or chunk-boundary walls/canyons.
    /// Allocates 0 bytes.
    /// </summary>
    public int SyncChunkFromVoxelWorld(IVoxelVolume world, int chunkX, int chunkY, int chunkZ)
    {
        ArgumentNullException.ThrowIfNull(world);

        int cMinX = chunkX * VoxelChunk.SizeX;
        int cMinY = chunkY * VoxelChunk.SizeY;
        int cMinZ = chunkZ * VoxelChunk.SizeZ;

        int minLx = Math.Max(0, cMinX - OriginX);
        int minLy = Math.Max(0, cMinY - OriginY);
        int minLz = Math.Max(0, cMinZ - OriginZ);
        int maxLx = Math.Min(SizeX - 1, (cMinX + VoxelChunk.SizeX - 1) - OriginX);
        int maxLy = Math.Min(SizeY - 1, (cMinY + VoxelChunk.SizeY - 1) - OriginY);
        int maxLz = Math.Min(SizeZ - 1, (cMinZ + VoxelChunk.SizeZ - 1) - OriginZ);

        if (minLx > maxLx || minLy > maxLy || minLz > maxLz)
        {
            return 0;
        }

        int synced = 0;
        for (int ly = minLy; ly <= maxLy; ly++)
        {
            int wy = OriginY + ly;
            int yBase = ly * SizeZ;
            for (int lz = minLz; lz <= maxLz; lz++)
            {
                int wz = OriginZ + lz;
                int rowBase = (yBase + lz) * SizeX;
                for (int lx = minLx; lx <= maxLx; lx++)
                {
                    int wx = OriginX + lx;
                    int idx = rowBase + lx;
                    Voxel v = world.GetVoxel(wx, wy, wz);
                    ref var cell = ref _cells[idx];

                    if (v.IsSolid)
                    {
                        cell.IsSolid = true;
                        cell.IsBreached = false;
                        cell.IsConfined = false;
                        cell.VoxelMaterialId = (ushort)v.Material;
                        cell.MaterialId = DfPressurizedHydrologyEngine.MapMaterialIdToDfCode(v.Material);
                        cell.MudSilt = v.Sliders.MudSiltLevel;
                        cell.WaterDepth = 0;
                        cell.SuspendedSilt = 0;
                        cell.PressureHeadKPa = 0.0f;
                        cell.FlowVelocityX = 0.0f;
                        cell.FlowVelocityY = 0.0f;
                        cell.FlowVelocityZ = 0.0f;
                    }
                    else if (v.IsFluid && v.FluidVolume > 0)
                    {
                        cell.IsSolid = false;
                        cell.VoxelMaterialId = 0;
                        cell.MaterialId = DfMaterialManifest.MatNone;
                        cell.WaterDepth = v.FluidDepth1To7;
                        EnsureActive(idx);
                    }
                    else
                    {
                        cell.IsSolid = false;
                        cell.IsBreached = false;
                        cell.IsConfined = false;
                        cell.VoxelMaterialId = 0;
                        cell.MaterialId = DfMaterialManifest.MatNone;
                        cell.WaterDepth = 0;
                        cell.SuspendedSilt = 0;
                        cell.PressureHeadKPa = 0.0f;
                        cell.FlowVelocityX = 0.0f;
                        cell.FlowVelocityY = 0.0f;
                        cell.FlowVelocityZ = 0.0f;
                    }
                    synced++;
                }
            }
        }

        // Wake exposed fluid cells inside the chunk AND 1 voxel beyond its 6 boundary faces.
        int wakeMinX = Math.Max(0, minLx - 1);
        int wakeMinY = Math.Max(0, minLy - 1);
        int wakeMinZ = Math.Max(0, minLz - 1);
        int wakeMaxX = Math.Min(SizeX - 1, maxLx + 1);
        int wakeMaxY = Math.Min(SizeY - 1, maxLy + 1);
        int wakeMaxZ = Math.Min(SizeZ - 1, maxLz + 1);

        for (int ly = wakeMinY; ly <= wakeMaxY; ly++)
        {
            int yBase = ly * SizeZ;
            for (int lz = wakeMinZ; lz <= wakeMaxZ; lz++)
            {
                int rowBase = (yBase + lz) * SizeX;
                for (int lx = wakeMinX; lx <= wakeMaxX; lx++)
                {
                    int idx = rowBase + lx;
                    if (IsCliffOrGravityExposed(idx))
                    {
                        EnsurePriority(idx);
                    }
                }
            }
        }

        return synced;
    }

    /// <summary>
    /// Scans fluid cells in the simulator and wakes + prioritizes any cell bordering an open air/partial cell
    /// radially below or bordering an open air cell tangentially beside a cliff edge. Allocates 0 bytes.
    /// </summary>
    public int WakeExposedFluidCells()
    {
        int woken = 0;
        for (int i = 0; i < _activeCount; i++)
        {
            int idx = _activeIndices[i];
            if (IsCliffOrGravityExposed(idx))
            {
                EnsurePriority(idx);
                woken++;
            }
        }
        return woken;
    }

    /// <summary>
    /// Writes updated fluid depths and mud silt levels back to <paramref name="world"/>.
    /// </summary>
    public int SyncToVoxelWorld(VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        int updated = 0;

        for (int i = 0; i < _activeCount; i++)
        {
            int idx = _activeIndices[i];
            ref readonly var cell = ref _cells[idx];
            if (cell.IsSolid) continue;

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            int wx = OriginX + lx;
            int wy = OriginY + ly;
            int wz = OriginZ + lz;

            if (world.StreamsChunks &&
                !world.TryGetChunk(VoxelWorld.WorldToChunk(wx, wy, wz, out _, out _, out _), out _))
            {
                continue;
            }

            Voxel existing = world.GetVoxel(wx, wy, wz);
            if (cell.WaterDepth > 0)
            {
                byte vol = (byte)Math.Clamp((int)MathF.Round((cell.WaterDepth / 7.0f) * 255.0f), 1, 255);
                if (!existing.IsFluid || existing.FluidVolume != vol)
                {
                    var sliders = existing.Sliders.WithMoisture(1.0f).WithSilt(cell.MudSilt);
                    var fluid = new Voxel(
                        MaterialId.LiquidWater,
                        existing.TemperatureK,
                        existing.Bioluminescence,
                        VoxelFlags.Fluid | VoxelFlags.Transparent,
                        existing.LightLevel,
                        vol,
                        sliders);
                    world.SetVoxel(wx, wy, wz, in fluid);
                    updated++;
                }
            }
            else if (existing.IsFluid)
            {
                world.SetVoxel(wx, wy, wz, Voxel.Air);
                updated++;
            }
        }

        return updated;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EnsureActive(int idx)
    {
        if (_activeFlags[idx] == 0)
        {
            _activeFlags[idx] = 1;
            _activeIndices[_activeCount++] = idx;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EnsurePriority(int idx)
    {
        EnsureActive(idx);
        if (_priorityFlags[idx] == 0 && _priorityCount < _priorityIndices.Length)
        {
            _priorityFlags[idx] = 1;
            _priorityIndices[_priorityTail] = idx;
            _priorityTail++;
            if (_priorityTail == _priorityIndices.Length)
            {
                _priorityTail = 0;
            }
            _priorityCount++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WakeNeighborFluidCells(int lx, int ly, int lz)
    {
        for (int dir = 0; dir < 6; dir++)
        {
            int nx = lx + DirX[dir];
            int ny = ly + DirY[dir];
            int nz = lz + DirZ[dir];
            if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
            {
                continue;
            }

            int nIdx = GetLocalIndex(nx, ny, nz);
            ref readonly var nb = ref _cells[nIdx];
            if (!nb.IsSolid && nb.WaterDepth > 0)
            {
                EnsurePriority(nIdx);
            }
        }
    }

    private bool IsCliffOrGravityExposed(int idx)
    {
        ref readonly var cell = ref _cells[idx];
        if (cell.IsSolid || cell.WaterDepth == 0)
        {
            return false;
        }

        DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
        Vector3 gDir = _gDirs[idx];
        float rCurr = _radii[idx];

        for (int dir = 0; dir < 6; dir++)
        {
            int nx = lx + DirX[dir];
            int ny = ly + DirY[dir];
            int nz = lz + DirZ[dir];
            if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
            {
                continue;
            }

            int nIdx = GetLocalIndex(nx, ny, nz);
            ref readonly var nb = ref _cells[nIdx];
            if (nb.IsSolid)
            {
                continue;
            }

            float dot = (DirX[dir] * gDir.X) + (DirY[dir] * gDir.Y) + (DirZ[dir] * gDir.Z);
            if (dot > OutwardFallDotMin && ((_radii[nIdx] - rCurr) * GravitySign) > 1e-3f && nb.WaterDepth < 7)
            {
                return true;
            }

            if (MathF.Abs(dot) <= TangentialDotMax && (nb.WaterDepth == 0 || nb.WaterDepth + 1 < cell.WaterDepth))
            {
                return true;
            }
        }

        return false;
    }

    private bool HasOpenOutwardDrop(int lx, int ly, int lz)
    {
        int idx = GetLocalIndex(lx, ly, lz);
        Vector3 gDir = _gDirs[idx];
        float rCurr = _radii[idx];

        int bestDir = -1;
        float bestDot = OutwardFallDotMin;
        for (int dir = 0; dir < 6; dir++)
        {
            float dot = (DirX[dir] * gDir.X) + (DirY[dir] * gDir.Y) + (DirZ[dir] * gDir.Z);
            if (dot > bestDot)
            {
                bestDot = dot;
                bestDir = dir;
            }
        }

        if (bestDir < 0)
        {
            return false;
        }

        int ox = lx + DirX[bestDir];
        int oy = ly + DirY[bestDir];
        int oz = lz + DirZ[bestDir];
        if ((uint)ox >= (uint)SizeX || (uint)oy >= (uint)SizeY || (uint)oz >= (uint)SizeZ)
        {
            return false;
        }

        int oIdx = GetLocalIndex(ox, oy, oz);
        if (((_radii[oIdx] - rCurr) * GravitySign) <= 1e-3f)
        {
            return false;
        }

        ref readonly var below = ref _cells[oIdx];
        return !below.IsSolid && below.WaterDepth < 7;
    }

    private void CompactActiveList()
    {
        int write = 0;
        for (int i = 0; i < _activeCount; i++)
        {
            int idx = _activeIndices[i];
            ref readonly var cell = ref _cells[idx];
            bool keep = !cell.IsSolid &&
                        (cell.WaterDepth > 0 ||
                         cell.SuspendedSilt > 0 ||
                         cell.PressureHeadKPa > 0.0f ||
                         cell.VelocityMagnitude > 1e-4f);
            if (keep)
            {
                _activeIndices[write++] = idx;
            }
            else
            {
                _activeFlags[idx] = 0;
            }
        }
        _activeCount = write;
    }

    /// <summary>
    /// Executes a fixed 60Hz radial hydrology tick over active cells, capping per-tick work
    /// via <see cref="MaxActiveCellsPerTick"/> and an amortized ring cursor when active cells exceed budget.
    /// Zero heap allocations in steady state.
    /// </summary>
    public void Step(ulong microTickIndex)
    {
        CompactActiveList();
        if (_activeCount == 0)
        {
            _activeRingCursor = 0;
            LastTickProcessedCells = 0;
            MaxPressureHeadObserved = 0.0f;
            return;
        }

        int budget = Math.Clamp(MaxActiveCellsPerTick, 1, _stepBatch.Length);
        int batchCount = Math.Min(_activeCount, budget);
        if (_activeRingCursor >= _activeCount)
        {
            _activeRingCursor = 0;
        }

        _currentBatchStamp++;
        if (_currentBatchStamp == 0)
        {
            Array.Clear(_batchStamp, 0, _batchStamp.Length);
            _currentBatchStamp = 1;
        }

        int taken = 0;
        while (_priorityCount > 0 && taken < batchCount)
        {
            int pIdx = _priorityIndices[_priorityHead];
            _priorityHead++;
            if (_priorityHead == _priorityIndices.Length)
            {
                _priorityHead = 0;
            }
            _priorityCount--;
            _priorityFlags[pIdx] = 0;

            ref readonly var pCell = ref _cells[pIdx];
            if (pCell.IsSolid ||
                (pCell.WaterDepth == 0 &&
                 pCell.SuspendedSilt == 0 &&
                 pCell.PressureHeadKPa <= 0.0f &&
                 pCell.VelocityMagnitude <= 1e-4f))
            {
                continue;
            }

            if (_batchStamp[pIdx] != _currentBatchStamp)
            {
                _batchStamp[pIdx] = _currentBatchStamp;
                _stepBatch[taken++] = pIdx;
            }
        }

        int scanned = 0;
        while (taken < batchCount && scanned < _activeCount)
        {
            int aIdx = _activeIndices[_activeRingCursor];
            _activeRingCursor++;
            if (_activeRingCursor == _activeCount)
            {
                _activeRingCursor = 0;
            }
            scanned++;

            if (_batchStamp[aIdx] != _currentBatchStamp)
            {
                _batchStamp[aIdx] = _currentBatchStamp;
                _stepBatch[taken++] = aIdx;
            }
        }

        batchCount = taken;
        LastTickProcessedCells = batchCount;
        Span<int> batch = _stepBatch.AsSpan(0, batchCount);

        // 1. Sort batch cells along gravity direction (outermost first when +1f, innermost first when -1f)
        //    so free-falling radial columns advance cleanly without single-tick multi-voxel teleportation.
        if (GravitySign >= 0.0f)
        {
            SortActiveByRadiusDescending(batch, _radii);
        }
        else
        {
            SortActiveByRadiusAscending(batch, _radii);
        }

        // 2. Radial gravity outward flow (ranked by dot(neighborDir, gDir) > 0).
        StepRadialGravity(microTickIndex, batch);

        // 3. Compute radial hydrostatic pressure heads and confinement across connected wet cells.
        StepRadialHydrostaticPressure(batch);

        // 4. Pressurized inward U-tube / conduit flow when PressureHeadKPa exceeds local column weight.
        StepRadialPressurizedFlow(microTickIndex, batch);

        // 5. Evaluate radial/tangential hydrostatic shear stress on adjacent walls (optional blowouts).
        if (EnableWallBlowouts)
        {
            StepWallShearStressAndBlowouts(batch);
        }

        // 6. Silt scour and deposition against radially outward solid shell faces.
        StepRadialSiltScourAndDeposition(batch);

        // 7. Tangential equalization (|dot(neighborDir, gDir)| ~ 0) using start-of-phase snapshot.
        StepTangentialEqualization(microTickIndex, batch);

        // 8. Refresh post-step hydrostatic pressure head & confinement state.
        StepRadialHydrostaticPressure(batch);
    }

    private void StepRadialGravity(ulong microTickIndex, ReadOnlySpan<int> batch)
    {
        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var curr = ref _cells[idx];
            if (curr.IsSolid || curr.WaterDepth == 0)
            {
                continue;
            }

            Vector3 gDir = _gDirs[idx];
            float radialVel = Vector3.Dot(curr.Velocity, gDir);

            // If fluid currently has strong radially inward momentum (-gDir) from a pressurized spout,
            // decelerate under radial gravity at 60Hz before allowing outward fall.
            if (radialVel < -0.5f)
            {
                float decel = GravityMs2 * FixedDt;
                Vector3 v = curr.Velocity + (gDir * decel);
                if (Vector3.Dot(v, gDir) > 0.0f)
                {
                    v -= gDir * Vector3.Dot(v, gDir);
                }
                curr.FlowVelocityX = v.X;
                curr.FlowVelocityY = v.Y;
                curr.FlowVelocityZ = v.Z;
                continue;
            }

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            int tieRot = (int)((microTickIndex + (ulong)(lx + ly + lz)) % 6UL);
            RankCardinalNeighbors(gDir, rankedDirs, rankedDots, tieRot);

            float fallSpeed = MathF.Sqrt(2.0f * GravityMs2 * 1.0f);

            for (int r = 0; r < 6 && curr.WaterDepth > 0; r++)
            {
                float dot = rankedDots[r];
                if (dot <= OutwardFallDotMin)
                {
                    break;
                }

                int dir = rankedDirs[r];
                int nx = lx + DirX[dir];
                int ny = ly + DirY[dir];
                int nz = lz + DirZ[dir];

                if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                {
                    continue;
                }

                int nIdx = GetLocalIndex(nx, ny, nz);
                // Strictly move down the gravitational potential gradient (prevents r->0 equal-radius ping-pong).
                if (((_radii[nIdx] - _radii[idx]) * GravitySign) <= 1e-3f)
                {
                    continue;
                }

                ref var below = ref _cells[nIdx];
                if (below.IsSolid || below.WaterDepth >= 7)
                {
                    continue;
                }

                byte transfer = (byte)Math.Min((int)curr.WaterDepth, 7 - below.WaterDepth);
                curr.WaterDepth -= transfer;
                below.WaterDepth += transfer;

                Vector3 nDir = new(DirX[dir], DirY[dir], DirZ[dir]);
                Vector3 flowVel = nDir * fallSpeed;
                below.FlowVelocityX = flowVel.X;
                below.FlowVelocityY = flowVel.Y;
                below.FlowVelocityZ = flowVel.Z;

                EnsurePriority(nIdx);
                WakeNeighborFluidCells(lx, ly, lz);
            }
        }
    }

    private void StepRadialHydrostaticPressure(ReadOnlySpan<int> batch)
    {
        float unitVoxelPressureKPa = (FluidDensityKgM3 * GravityMs2 * 1.0f) / 1000.0f;
        float maxP = 0.0f;
        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        // Pass 1: Initialize local fraction pressure and radial confinement flag.
        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var cell = ref _cells[idx];
            if (cell.IsSolid || cell.WaterDepth == 0)
            {
                cell.PressureHeadKPa = 0.0f;
                cell.IsConfined = false;
                continue;
            }

            float localP = (cell.WaterDepth / 7.0f) * unitVoxelPressureKPa;
            cell.PressureHeadKPa = localP;
            if (localP > maxP) maxP = localP;

            if (cell.IsFull)
            {
                DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
                RankCardinalNeighbors(_gDirs[idx], rankedDirs, rankedDots);

                // Most inward cardinal neighbor (lowest dot < 0) determines confinement.
                int inwardDir = rankedDirs[5];
                int ix = lx + DirX[inwardDir];
                int iy = ly + DirY[inwardDir];
                int iz = lz + DirZ[inwardDir];

                bool inwardBlockedOrFull = false;
                if ((uint)ix < (uint)SizeX && (uint)iy < (uint)SizeY && (uint)iz < (uint)SizeZ)
                {
                    ref readonly var inward = ref _cells[GetLocalIndex(ix, iy, iz)];
                    inwardBlockedOrFull = inward.IsSolid || inward.IsFull;
                }
                else
                {
                    inwardBlockedOrFull = true;
                }

                cell.IsConfined = inwardBlockedOrFull;
            }
            else
            {
                cell.IsConfined = false;
            }
        }

        // Pass 2: Conservative radial hydrostatic propagation: P_i = max(P_i, P_n + (r_i - r_n) * unitP).
        int maxPasses = batch.Length > 256 ? 12 : 32;
        bool changed = true;
        for (int pass = 0; pass < maxPasses && changed; pass++)
        {
            changed = false;
            for (int i = 0; i < batch.Length; i++)
            {
                int idx = batch[i];
                ref var cell = ref _cells[idx];
                if (cell.IsSolid || cell.WaterDepth == 0)
                {
                    continue;
                }

                DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
                float rCell = _radii[idx];

                for (int dir = 0; dir < 6; dir++)
                {
                    int nx = lx + DirX[dir];
                    int ny = ly + DirY[dir];
                    int nz = lz + DirZ[dir];
                    if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                    {
                        continue;
                    }

                    int nIdx = GetLocalIndex(nx, ny, nz);
                    ref readonly var neighbor = ref _cells[nIdx];
                    if (neighbor.IsSolid || neighbor.WaterDepth == 0)
                    {
                        continue;
                    }

                    float downDepthDelta = (rCell - _radii[nIdx]) * GravitySign;

                    // Full/confined cells transmit Pascal hydrostatic head in all directions;
                    // actively flowing conduit cells (WaterDepth >= 5) also sustain tangential head propagation.
                    if (!neighbor.IsFull && !neighbor.IsConfined)
                    {
                        bool activeConduit = neighbor.WaterDepth >= 5 && MathF.Abs(downDepthDelta) <= 0.45f;
                        bool partialColumn = downDepthDelta > 0.1f && neighbor.WaterDepth >= 4;
                        if (!activeConduit && !partialColumn)
                        {
                            continue;
                        }
                    }

                    float candidateP = neighbor.PressureHeadKPa + (downDepthDelta * unitVoxelPressureKPa);
                    if (candidateP > cell.PressureHeadKPa + 1e-3f)
                    {
                        cell.PressureHeadKPa = candidateP;
                        if (candidateP > maxP) maxP = candidateP;
                        changed = true;
                    }
                }
            }
        }

        MaxPressureHeadObserved = maxP;
    }

    private void StepRadialPressurizedFlow(ulong microTickIndex, ReadOnlySpan<int> batch)
    {
        float unitVoxelPressureKPa = (FluidDensityKgM3 * GravityMs2 * 1.0f) / 1000.0f;
        float minInwardThreshold = unitVoxelPressureKPa * 1.25f;

        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var curr = ref _cells[idx];
            if (curr.IsSolid || curr.WaterDepth < 4 || curr.PressureHeadKPa <= minInwardThreshold)
            {
                continue;
            }

            Vector3 gDir = _gDirs[idx];
            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            int tieRot = (int)((microTickIndex + (ulong)(lx + ly + lz)) % 6UL);
            RankCardinalNeighbors(gDir, rankedDirs, rankedDots, tieRot);

            float rCurr = _radii[idx];

            // Iterate from most radially inward (rank 5) upward toward tangential.
            for (int r = 5; r >= 0 && curr.WaterDepth >= 4; r--)
            {
                float dot = rankedDots[r];
                if (dot >= InwardDotMax)
                {
                    break;
                }

                int dir = rankedDirs[r];
                int nx = lx + DirX[dir];
                int ny = ly + DirY[dir];
                int nz = lz + DirZ[dir];
                if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                {
                    continue;
                }

                int nIdx = GetLocalIndex(nx, ny, nz);
                ref var inward = ref _cells[nIdx];
                if (inward.IsSolid || inward.IsFull)
                {
                    continue;
                }

                float climb = MathF.Max(0.25f, (rCurr - _radii[nIdx]) * GravitySign);
                float requiredP = unitVoxelPressureKPa * (1.0f + (0.25f * climb));
                if (curr.PressureHeadKPa <= requiredP)
                {
                    continue;
                }

                float excessKPa = curr.PressureHeadKPa - requiredP;
                float deltaPPa = excessKPa * 1000.0f;
                float jetSpeed = Math.Clamp(MathF.Sqrt(2.0f * MathF.Max(0.0f, deltaPPa) / FluidDensityKgM3), 1.5f, 20.0f);

                byte maxShare = (byte)Math.Max(1, curr.WaterDepth / 2);
                byte needed = (byte)(7 - inward.WaterDepth);
                byte transfer = needed < maxShare ? needed : maxShare;
                if (transfer == 0)
                {
                    continue;
                }

                curr.WaterDepth -= transfer;
                inward.WaterDepth += transfer;

                Vector3 inwardVec = -gDir;
                Vector3 jetVel = inwardVec * jetSpeed;
                inward.FlowVelocityX = jetVel.X;
                inward.FlowVelocityY = jetVel.Y;
                inward.FlowVelocityZ = jetVel.Z;
                curr.FlowVelocityX = jetVel.X;
                curr.FlowVelocityY = jetVel.Y;
                curr.FlowVelocityZ = jetVel.Z;

                inward.PressureHeadKPa = MathF.Max(inward.PressureHeadKPa, curr.PressureHeadKPa - (climb * unitVoxelPressureKPa));
                EnsureActive(nIdx);
            }
        }
    }

    private void StepWallShearStressAndBlowouts(ReadOnlySpan<int> batch)
    {
        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var water = ref _cells[idx];
            if (water.IsSolid || water.WaterDepth == 0 || water.PressureHeadKPa <= 0.0f)
            {
                continue;
            }

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            for (int dir = 0; dir < 6; dir++)
            {
                int nx = lx + DirX[dir];
                int ny = ly + DirY[dir];
                int nz = lz + DirZ[dir];
                if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                {
                    continue;
                }

                int nIdx = GetLocalIndex(nx, ny, nz);
                ref var wall = ref _cells[nIdx];
                if (!wall.IsSolid)
                {
                    continue;
                }

                if (water.PressureHeadKPa > wall.StructuralStressKPa)
                {
                    wall.StructuralStressKPa = water.PressureHeadKPa;
                }

                float shearYield = wall.VoxelMaterialId != 0
                    ? MaterialRegistry.GetProperties((MaterialId)wall.VoxelMaterialId).ShearYield
                    : DfMaterialManifest.Get(wall.MaterialId).ShearYield;

                // Natural equilibrium ocean/lake shorelines (~10-115 kPa) are pre-settled; only extreme overpressure (>220 kPa) blows out walls.
                float effectiveBlowoutThreshold = MathF.Max(shearYield, 220.0f);
                if (shearYield > 0.0f && water.PressureHeadKPa > effectiveBlowoutThreshold)
                {
                    ushort breachedDfMat = wall.MaterialId;
                    ushort breachedVoxelMat = wall.VoxelMaterialId != 0
                        ? wall.VoxelMaterialId
                        : (ushort)DfPressurizedHydrologyEngine.MapDfCodeToMaterialId(breachedDfMat);

                    wall.IsSolid = false;
                    wall.IsBreached = true;
                    wall.MaterialId = DfMaterialManifest.MatNone;
                    wall.VoxelMaterialId = 0;
                    TotalWallBlowouts++;

                    float burstSpeed = MathF.Min(20.0f, MathF.Sqrt(2.0f * (water.PressureHeadKPa * 1000.0f) / FluidDensityKgM3));
                    Vector3 burstDir = new(DirX[dir], DirY[dir], DirZ[dir]);
                    Vector3 burstVel = burstDir * burstSpeed;
                    wall.FlowVelocityX = burstVel.X;
                    wall.FlowVelocityY = burstVel.Y;
                    wall.FlowVelocityZ = burstVel.Z;

                    byte take = water.WaterDepth;
                    water.WaterDepth = 0;
                    wall.WaterDepth = take;
                    wall.PressureHeadKPa = water.PressureHeadKPa;
                    EnsureActive(nIdx);

                    if (_breachCount < _breachBuffer.Length)
                    {
                        _breachBuffer[_breachCount++] = new DfHydrologyBreachEvent(
                            OriginX + nx,
                            OriginY + ny,
                            OriginZ + nz,
                            breachedDfMat,
                            breachedVoxelMat,
                            water.PressureHeadKPa,
                            shearYield,
                            burstSpeed,
                            take);
                    }
                }
            }
        }
    }

    private void StepRadialSiltScourAndDeposition(ReadOnlySpan<int> batch)
    {
        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var cell = ref _cells[idx];
            if (cell.IsSolid || cell.WaterDepth == 0)
            {
                continue;
            }

            float speed = cell.VelocityMagnitude;
            if (speed < ErosionVelocityThreshold && !(speed <= DepositionVelocityThreshold && cell.SuspendedSilt > 0))
            {
                continue;
            }

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            RankCardinalNeighbors(_gDirs[idx], rankedDirs, rankedDots);
            int outwardDir = rankedDirs[0];
            if (rankedDots[0] <= OutwardFallDotMin)
            {
                continue;
            }

            int ox = lx + DirX[outwardDir];
            int oy = ly + DirY[outwardDir];
            int oz = lz + DirZ[outwardDir];
            if ((uint)ox >= (uint)SizeX || (uint)oy >= (uint)SizeY || (uint)oz >= (uint)SizeZ)
            {
                continue;
            }

            ref var floor = ref _cells[GetLocalIndex(ox, oy, oz)];
            if (!floor.IsSolid)
            {
                continue;
            }

            if (speed >= ErosionVelocityThreshold && floor.MudSilt > 0)
            {
                floor.MudSilt--;
                cell.SuspendedSilt = (byte)Math.Min(10, cell.SuspendedSilt + 1);
                TotalSiltScoured++;
            }
            else if (speed <= DepositionVelocityThreshold && cell.SuspendedSilt > 0 && floor.MudSilt < 3)
            {
                floor.MudSilt++;
                cell.SuspendedSilt--;
                TotalSiltDeposited++;
            }
        }
    }

    private void StepTangentialEqualization(ulong microTickIndex, ReadOnlySpan<int> batch)
    {
        // Copy batch cells and their 6 cardinal neighbors into _scratch in O(batch.Length) time.
        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            _scratch[idx] = _cells[idx];

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            for (int dir = 0; dir < 6; dir++)
            {
                int nx = lx + DirX[dir];
                int ny = ly + DirY[dir];
                int nz = lz + DirZ[dir];
                if ((uint)nx < (uint)SizeX && (uint)ny < (uint)SizeY && (uint)nz < (uint)SizeZ)
                {
                    int nIdx = GetLocalIndex(nx, ny, nz);
                    _scratch[nIdx] = _cells[nIdx];
                }
            }
        }

        float unitVoxelPressureKPa = (FluidDensityKgM3 * GravityMs2 * 1.0f) / 1000.0f;
        float pressurizedThreshold = unitVoxelPressureKPa * 1.15f;

        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        for (int i = 0; i < batch.Length; i++)
        {
            int idx = batch[i];
            ref var cell = ref _cells[idx];
            ref readonly var scratchCell = ref _scratch[idx];
            if (cell.IsSolid || cell.WaterDepth == 0)
            {
                continue;
            }

            Vector3 gDir = _gDirs[idx];
            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            int tieRot = (int)((microTickIndex + (ulong)(lx + ly + lz)) % 6UL);
            RankCardinalNeighbors(gDir, rankedDirs, rankedDots, tieRot);

            int minDelta = scratchCell.PressureHeadKPa > pressurizedThreshold ? 1 : 2;
            bool movedCardinally = false;

            for (int r = 0; r < 6 && cell.WaterDepth > 0; r++)
            {
                float dot = rankedDots[r];
                if (dot > TangentialDotMax || dot < -TangentialDotMax)
                {
                    continue;
                }

                int dir = rankedDirs[r];
                int nx = lx + DirX[dir];
                int ny = ly + DirY[dir];
                int nz = lz + DirZ[dir];
                if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                {
                    continue;
                }

                int nIdx = GetLocalIndex(nx, ny, nz);
                ref var target = ref _cells[nIdx];
                ref readonly var targetSnap = ref _scratch[nIdx];
                if (target.IsSolid || targetSnap.WaterDepth >= scratchCell.WaterDepth)
                {
                    continue;
                }

                int delta = scratchCell.WaterDepth - targetSnap.WaterDepth;
                bool cliffSpillUnit = cell.WaterDepth == 1 && targetSnap.WaterDepth == 0 && HasOpenOutwardDrop(nx, ny, nz);
                if (cell.WaterDepth <= 1 && !cliffSpillUnit)
                {
                    continue;
                }
                if (!cliffSpillUnit && delta < minDelta)
                {
                    continue;
                }

                byte transfer = cliffSpillUnit
                    ? (byte)1
                    : (delta >= 2
                        ? (byte)Math.Clamp(delta / 2, 1, cell.WaterDepth - 1)
                        : (byte)1);

                if (target.WaterDepth + transfer > 7)
                {
                    transfer = (byte)(7 - target.WaterDepth);
                }
                if (transfer == 0)
                {
                    continue;
                }

                cell.WaterDepth -= transfer;
                target.WaterDepth += transfer;
                movedCardinally = true;

                Vector3 tanDir = new(DirX[dir], DirY[dir], DirZ[dir]);
                Vector3 tanVel = tanDir * 1.5f;
                target.FlowVelocityX = tanVel.X;
                target.FlowVelocityY = tanVel.Y;
                target.FlowVelocityZ = tanVel.Z;

                EnsurePriority(nIdx);
                WakeNeighborFluidCells(lx, ly, lz);
            }

            // Diagonal tangential slope-seeking fallback (prevents water from stalling on curved-shell diagonal steps
            // without draining depth-1 resting films or cutting radially past solid catch-basin edges).
            if (!movedCardinally && cell.WaterDepth > 1)
            {
                const float invSqrt2 = 0.70710678f;
                int bestDiagIdx = -1;
                float bestPotGain = 0.05f;
                Vector3 bestDiagDir = Vector3.Zero;

                for (int d0 = 0; d0 < 6; d0++)
                {
                    for (int d1 = d0 + 1; d1 < 6; d1++)
                    {
                        int ox = DirX[d0] + DirX[d1];
                        int oy = DirY[d0] + DirY[d1];
                        int oz = DirZ[d0] + DirZ[d1];
                        if ((ox == 0 && oy == 0 && oz == 0) || (Math.Abs(ox) + Math.Abs(oy) + Math.Abs(oz) != 2))
                        {
                            continue;
                        }

                        float diagDot = ((ox * gDir.X) + (oy * gDir.Y) + (oz * gDir.Z)) * invSqrt2;
                        if (MathF.Abs(diagDot) > TangentialDotMax)
                        {
                            continue;
                        }

                        int nx = lx + ox;
                        int ny = ly + oy;
                        int nz = lz + oz;
                        if ((uint)nx >= (uint)SizeX || (uint)ny >= (uint)SizeY || (uint)nz >= (uint)SizeZ)
                        {
                            continue;
                        }

                        int nIdx = GetLocalIndex(nx, ny, nz);
                        ref readonly var diagCell = ref _cells[nIdx];
                        if (diagCell.IsSolid || diagCell.WaterDepth >= 7)
                        {
                            continue;
                        }

                        int diagDelta = cell.WaterDepth - diagCell.WaterDepth;
                        if (diagDelta < minDelta)
                        {
                            continue;
                        }

                        float potGain = (_radii[nIdx] - _radii[idx]) * GravitySign;
                        if (potGain > bestPotGain)
                        {
                            bestPotGain = potGain;
                            bestDiagIdx = nIdx;
                            bestDiagDir = new Vector3(ox, oy, oz);
                        }
                    }
                }

                if (bestDiagIdx >= 0)
                {
                    ref var diagTarget = ref _cells[bestDiagIdx];
                    int diagDelta = cell.WaterDepth - diagTarget.WaterDepth;
                    byte transfer = diagDelta >= 2
                        ? (byte)Math.Clamp(diagDelta / 2, 1, cell.WaterDepth - 1)
                        : (byte)1;
                    if (diagTarget.WaterDepth + transfer > 7)
                    {
                        transfer = (byte)(7 - diagTarget.WaterDepth);
                    }
                    if (transfer > 0)
                    {
                        cell.WaterDepth -= transfer;
                        diagTarget.WaterDepth += transfer;
                        Vector3 flowVel = Vector3.Normalize(bestDiagDir) * 1.6f;
                        diagTarget.FlowVelocityX = flowVel.X;
                        diagTarget.FlowVelocityY = flowVel.Y;
                        diagTarget.FlowVelocityZ = flowVel.Z;
                        EnsurePriority(bestDiagIdx);
                        WakeNeighborFluidCells(lx, ly, lz);
                    }
                }
            }

            if (cell.WaterDepth > 0 && IsCliffOrGravityExposed(idx))
            {
                EnsurePriority(idx);
            }
        }
    }

    private static void SortActiveByRadiusDescending(Span<int> indices, float[] radii)
    {
        if (indices.Length <= 1)
        {
            return;
        }
        QuickSortDescending(indices, radii, 0, indices.Length - 1);
    }

    private static void SortActiveByRadiusAscending(Span<int> indices, float[] radii)
    {
        if (indices.Length <= 1)
        {
            return;
        }
        QuickSortAscending(indices, radii, 0, indices.Length - 1);
    }

    private static void QuickSortAscending(Span<int> indices, float[] radii, int left, int right)
    {
        while (left < right)
        {
            if (right - left <= 16)
            {
                for (int i = left + 1; i <= right; i++)
                {
                    int keyIdx = indices[i];
                    float keyR = radii[keyIdx];
                    int j = i - 1;
                    while (j >= left && radii[indices[j]] > keyR)
                    {
                        indices[j + 1] = indices[j];
                        j--;
                    }
                    indices[j + 1] = keyIdx;
                }
                return;
            }

            int mid = left + ((right - left) >> 1);
            float pivot = radii[indices[mid]];
            int iPtr = left;
            int jPtr = right;

            while (iPtr <= jPtr)
            {
                while (radii[indices[iPtr]] < pivot) iPtr++;
                while (radii[indices[jPtr]] > pivot) jPtr--;
                if (iPtr <= jPtr)
                {
                    (indices[iPtr], indices[jPtr]) = (indices[jPtr], indices[iPtr]);
                    iPtr++;
                    jPtr--;
                }
            }

            if (jPtr - left < right - iPtr)
            {
                if (left < jPtr) QuickSortAscending(indices, radii, left, jPtr);
                left = iPtr;
            }
            else
            {
                if (iPtr < right) QuickSortAscending(indices, radii, iPtr, right);
                right = jPtr;
            }
        }
    }

    private static void QuickSortDescending(Span<int> indices, float[] radii, int left, int right)
    {
        while (left < right)
        {
            if (right - left <= 16)
            {
                for (int i = left + 1; i <= right; i++)
                {
                    int keyIdx = indices[i];
                    float keyR = radii[keyIdx];
                    int j = i - 1;
                    while (j >= left && radii[indices[j]] < keyR)
                    {
                        indices[j + 1] = indices[j];
                        j--;
                    }
                    indices[j + 1] = keyIdx;
                }
                return;
            }

            int mid = left + ((right - left) >> 1);
            float pivot = radii[indices[mid]];
            int iPtr = left;
            int jPtr = right;

            while (iPtr <= jPtr)
            {
                while (radii[indices[iPtr]] > pivot) iPtr++;
                while (radii[indices[jPtr]] < pivot) jPtr--;
                if (iPtr <= jPtr)
                {
                    (indices[iPtr], indices[jPtr]) = (indices[jPtr], indices[iPtr]);
                    iPtr++;
                    jPtr--;
                }
            }

            if (jPtr - left < right - iPtr)
            {
                if (left < jPtr) QuickSortDescending(indices, radii, left, jPtr);
                left = iPtr;
            }
            else
            {
                if (iPtr < right) QuickSortDescending(indices, radii, iPtr, right);
                right = jPtr;
            }
        }
    }

    /// <summary>
    /// Runs a deterministic, bounded pre-spawn hydrological and surface fluvial erosion warmup so
    /// seeded springs, waterfalls, lakes, and eroded channels are settled before player control begins.
    /// Allocates 0 bytes in the tick loop.
    /// </summary>
    public RadialHydrologyWarmupReceipt RunPreSpawnHydrologyAndErosionWarmup(
        VoxelWorld? world = null,
        int maxTicks = 48,
        double maxBudgetMs = 40.0,
        Vector3? playerPosition = null,
        bool enableChannelErosion = true)
    {
        int clampedTicks = Math.Clamp(maxTicks, 1, 256);
        double clampedBudgetMs = (double.IsFinite(maxBudgetMs) && maxBudgetMs > 0.0) ? maxBudgetMs : 40.0;
        Vector3 refPos = playerPosition ?? SphereCenter;
        int initialActive = _activeCount;
        int scouredBefore = TotalSiltScoured;
        int depositedBefore = TotalSiltDeposited;
        int erodedChannels = 0;
        int ticksRun = 0;

        long startStamp = Stopwatch.GetTimestamp();
        double ticksPerMs = Stopwatch.Frequency / 1000.0;

        for (int tick = 1; tick <= clampedTicks; tick++)
        {
            if (_activeCount == 0 && _waterfallEmitterCount == 0 && _manaSeaBreachCount == 0)
            {
                break;
            }

            ulong microTick = (ulong)tick;
            StepEmittersBreachesAndPuzzles(microTick, refPos, playerGrounded: true);
            Step(microTick);
            ticksRun++;

            if (enableChannelErosion && (tick % 3 == 0))
            {
                erodedChannels += StepChannelErosion(world, refPos, maxErodePerTick: 4);
            }

            double elapsedMs = (Stopwatch.GetTimestamp() - startStamp) / ticksPerMs;
            if (elapsedMs >= clampedBudgetMs)
            {
                break;
            }
        }

        int synced = world != null ? SyncToVoxelWorld(world) : 0;
        float totalElapsedMs = (float)((Stopwatch.GetTimestamp() - startStamp) / ticksPerMs);

        return new RadialHydrologyWarmupReceipt(
            ticksExecuted: ticksRun,
            initialActiveCells: initialActive,
            finalActiveCells: _activeCount,
            totalWaterVolume: TotalWaterVolume,
            siltScouredCount: TotalSiltScoured - scouredBefore,
            siltDepositedCount: TotalSiltDeposited - depositedBefore,
            erodedChannelVoxels: erodedChannels,
            syncedWorldVoxels: synced,
            elapsedMilliseconds: totalElapsedMs);
    }

    private int StepChannelErosion(VoxelWorld? world, Vector3 protectedOrigin, int maxErodePerTick)
    {
        if (_activeCount == 0 || maxErodePerTick <= 0)
        {
            return 0;
        }

        float minErodeSpeed = MathF.Max(ErosionVelocityThreshold, 2.5f);
        int eroded = 0;
        Span<int> rankedDirs = stackalloc int[6];
        Span<float> rankedDots = stackalloc float[6];

        for (int i = 0; i < _activeCount && eroded < maxErodePerTick; i++)
        {
            int idx = _activeIndices[i];
            ref var cell = ref _cells[idx];
            if (cell.IsSolid || cell.WaterDepth < 3 || cell.VelocityMagnitude < minErodeSpeed)
            {
                continue;
            }

            DecodeLocalCoords(idx, out int lx, out int ly, out int lz);
            RankCardinalNeighbors(_gDirs[idx], rankedDirs, rankedDots);
            int outwardDir = rankedDirs[0];
            if (rankedDots[0] <= OutwardFallDotMin)
            {
                continue;
            }

            int ox = lx + DirX[outwardDir];
            int oy = ly + DirY[outwardDir];
            int oz = lz + DirZ[outwardDir];
            if ((uint)ox >= (uint)SizeX || (uint)oy >= (uint)SizeY || (uint)oz >= (uint)SizeZ)
            {
                continue;
            }

            int nIdx = GetLocalIndex(ox, oy, oz);
            ref var floor = ref _cells[nIdx];
            if (!floor.IsSolid || !IsErodibleSurfaceSoil((MaterialId)floor.VoxelMaterialId))
            {
                continue;
            }

            int wx = OriginX + ox;
            int wy = OriginY + oy;
            int wz = OriginZ + oz;
            float dx = (wx + 0.5f) - protectedOrigin.X;
            float dy = (wy + 0.5f) - protectedOrigin.Y;
            float dz = (wz + 0.5f) - protectedOrigin.Z;
            if (((dx * dx) + (dy * dy) + (dz * dz)) <= 9.0f)
            {
                continue;
            }

            if (world != null && world.StreamsChunks &&
                !world.TryGetChunk(VoxelWorld.WorldToChunk(wx, wy, wz, out _, out _, out _), out _))
            {
                continue;
            }

            floor.IsSolid = false;
            floor.MaterialId = DfMaterialManifest.MatNone;
            floor.VoxelMaterialId = 0;
            floor.MudSilt = 0;

            byte transfer = (byte)Math.Clamp(cell.WaterDepth / 2, 1, 7);
            cell.WaterDepth -= transfer;
            floor.WaterDepth = transfer;
            floor.FlowVelocityX = cell.FlowVelocityX;
            floor.FlowVelocityY = cell.FlowVelocityY;
            floor.FlowVelocityZ = cell.FlowVelocityZ;
            cell.SuspendedSilt = (byte)Math.Min(10, cell.SuspendedSilt + 1);
            TotalSiltScoured++;
            EnsureActive(nIdx);

            world?.SetVoxel(wx, wy, wz, Voxel.Air);
            eroded++;
        }

        return eroded;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsErodibleSurfaceSoil(MaterialId mat) =>
        mat == MaterialId.SoilLoam ||
        mat == MaterialId.SoilSand ||
        mat == MaterialId.SoilClay ||
        mat == MaterialId.SoilSilt ||
        mat == MaterialId.SoilPeat ||
        mat == MaterialId.SoilHumus;
}
