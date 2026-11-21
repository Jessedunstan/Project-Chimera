using System;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Voxels;

/// <summary>
/// 2D Column Discovery & Line-of-Sight visibility states for Colony Exploration and Cartography.
/// Follows Law I (Pure C# Core, zero Godot dependencies) and Law V (Procedural derivation).
/// </summary>
public enum ColumnDiscoveryState : byte
{
    /// <summary>Undiscovered: pitch-black static fog shroud, unmapped by colony units.</summary>
    Undiscovered = 0,
    /// <summary>Explored: terrain column discovered previously, currently shrouded in static fog memory.</summary>
    ExploredFog = 1,
    /// <summary>Active: illuminated within current active vision circle of a colonist pawn, hero, or torch.</summary>
    ActiveLineOfSight = 2
}

/// <summary>
/// Active 2D unit vision emitter (player hero, colonist pawn, placed torch, or wildlife scout).
/// Pure unmanaged blittable struct (16 bytes).
/// </summary>
public readonly struct UnitVisionCircle
{
    public readonly int CenterWorldX;
    public readonly int CenterWorldZ;
    public readonly int RadiusMeters;
    public readonly byte UnitKind; // 0 = Hero, 1 = ColonistPawn, 2 = Torch, 3 = Wildlife, 4 = BarterNPC

    public UnitVisionCircle(int centerWorldX, int centerWorldZ, int radiusMeters, byte unitKind = 0)
    {
        CenterWorldX = centerWorldX;
        CenterWorldZ = centerWorldZ;
        RadiusMeters = radiusMeters;
        UnitKind = unitKind;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ContainsWorldPoint(int wx, int wz)
    {
        int dx = wx - CenterWorldX;
        int dz = wz - CenterWorldZ;
        return (dx * dx + dz * dz) <= (RadiusMeters * RadiusMeters);
    }
}

/// <summary>
/// High-performance 2D Colony Cartographic Exploration Bitmask.
/// - Manages a 2D grid of terrain columns centered around the colony or player.
/// - Stores 2 bits per terrain column (0 = Undiscovered, 1 = ExploredFog, 2 = ActiveLineOfSight).
/// - 4 columns per byte; a 256x256 column region requires exactly 16 KB of unmanaged memory.
/// - Employs a pre-allocated active index buffer to ensure 0 steady-state heap allocations during tick updates.
/// - Follows Law I (Zero Godot dependencies in Core) and Law V (Zero hardcoding).
/// </summary>
public sealed class ColonyExplorationBitmask
{
    public const int DefaultGridDimension = 256;
    private const int MaxActiveColumnsCapacity = 32768;

    private readonly int _width;
    private readonly int _height;
    private readonly int _originWorldX;
    private readonly int _originWorldZ;
    private readonly byte[] _mask;
    private readonly int[] _activeColumnIndices;
    private int _activeColumnCount;
    private int _discoveredColumnCount;

    public int Width => _width;
    public int Height => _height;
    public int OriginWorldX => _originWorldX;
    public int OriginWorldZ => _originWorldZ;
    public int TotalColumns => _width * _height;
    public int DiscoveredColumnCount => _discoveredColumnCount;
    public int ActiveColumnCount => _activeColumnCount;
    public float ExploredPercentage => TotalColumns > 0 ? (_discoveredColumnCount * 100.0f) / TotalColumns : 0.0f;

    public ColonyExplorationBitmask(int centerWorldX, int centerWorldZ, int width = DefaultGridDimension, int height = DefaultGridDimension)
    {
        if (width <= 0 || (width & 15) != 0)
            throw new ArgumentException("Width must be positive and a multiple of 16", nameof(width));
        if (height <= 0 || (height & 15) != 0)
            throw new ArgumentException("Height must be positive and a multiple of 16", nameof(height));

        _width = width;
        _height = height;
        _originWorldX = centerWorldX - (width / 2);
        _originWorldZ = centerWorldZ - (height / 2);

        int totalColumns = _width * _height;
        int bufferBytes = totalColumns / 4; // 2 bits per cell
        _mask = new byte[bufferBytes];
        _activeColumnIndices = new int[Math.Min(totalColumns, MaxActiveColumnsCapacity)];
        _activeColumnCount = 0;
        _discoveredColumnCount = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int WorldToLocalX(int worldX) => worldX - _originWorldX;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int WorldToLocalZ(int worldZ) => worldZ - _originWorldZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsInBounds(int lx, int lz) => (uint)lx < (uint)_width && (uint)lz < (uint)_height;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetIndex(int lx, int lz) => (lz * _width) + lx;

    /// <summary>
    /// Gets the discovery state of a terrain column at the given world coordinates.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ColumnDiscoveryState GetState(int worldX, int worldZ)
    {
        int lx = WorldToLocalX(worldX);
        int lz = WorldToLocalZ(worldZ);
        if (!IsInBounds(lx, lz)) return ColumnDiscoveryState.Undiscovered;

        int index = GetIndex(lx, lz);
        int byteIdx = index >> 2;
        int bitOffset = (index & 3) << 1;
        return (ColumnDiscoveryState)((_mask[byteIdx] >> bitOffset) & 3);
    }

    /// <summary>
    /// Sets the discovery state of a local terrain column.
    /// Returns true if the state changed.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool SetState(int worldX, int worldZ, ColumnDiscoveryState state)
    {
        int lx = WorldToLocalX(worldX);
        int lz = WorldToLocalZ(worldZ);
        if (!IsInBounds(lx, lz)) return false;

        int index = GetIndex(lx, lz);
        int byteIdx = index >> 2;
        int bitOffset = (index & 3) << 1;

        byte prev = (byte)((_mask[byteIdx] >> bitOffset) & 3);
        byte next = (byte)state;
        if (prev == next) return false;

        if (prev == 0 && next > 0) _discoveredColumnCount++;
        else if (prev > 0 && next == 0) _discoveredColumnCount--;

        _mask[byteIdx] = (byte)((_mask[byteIdx] & ~(3 << bitOffset)) | (next << bitOffset));
        return true;
    }

    /// <summary>
    /// Demotes all currently active line-of-sight columns to ExploredFog.
    /// Executes in O(active) time with 0 heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DemoteActiveToExplored()
    {
        for (int i = 0; i < _activeColumnCount; i++)
        {
            int index = _activeColumnIndices[i];
            int byteIdx = index >> 2;
            int bitOffset = (index & 3) << 1;

            byte current = (byte)((_mask[byteIdx] >> bitOffset) & 3);
            if (current == (byte)ColumnDiscoveryState.ActiveLineOfSight)
            {
                // Demote to ExploredFog (1)
                _mask[byteIdx] = (byte)((_mask[byteIdx] & ~(3 << bitOffset)) | (1 << bitOffset));
            }
        }
        _activeColumnCount = 0;
    }

    /// <summary>
    /// Reveals a circular area centered at (centerWorldX, centerWorldZ) with the given radius in meters.
    /// Marks newly illuminated columns as ActiveLineOfSight and registers them in the active index buffer.
    /// Operates with 0 steady-state heap allocations.
    /// </summary>
    public void RevealVisionCircle(int centerWorldX, int centerWorldZ, int radiusMeters, bool markActive = true)
    {
        if (radiusMeters <= 0) return;

        int minWorldX = centerWorldX - radiusMeters;
        int maxWorldX = centerWorldX + radiusMeters;
        int minWorldZ = centerWorldZ - radiusMeters;
        int maxWorldZ = centerWorldZ + radiusMeters;

        int minLx = Math.Max(0, WorldToLocalX(minWorldX));
        int maxLx = Math.Min(_width - 1, WorldToLocalX(maxWorldX));
        int minLz = Math.Max(0, WorldToLocalZ(minWorldZ));
        int maxLz = Math.Min(_height - 1, WorldToLocalZ(maxWorldZ));

        int radiusSq = radiusMeters * radiusMeters;
        ColumnDiscoveryState targetState = markActive ? ColumnDiscoveryState.ActiveLineOfSight : ColumnDiscoveryState.ExploredFog;
        byte targetVal = (byte)targetState;

        for (int lz = minLz; lz <= maxLz; lz++)
        {
            int wz = _originWorldZ + lz;
            int dz = wz - centerWorldZ;
            int dzSq = dz * dz;

            int rowOffset = lz * _width;

            for (int lx = minLx; lx <= maxLx; lx++)
            {
                int wx = _originWorldX + lx;
                int dx = wx - centerWorldX;
                if ((dx * dx + dzSq) > radiusSq) continue;

                int index = rowOffset + lx;
                int byteIdx = index >> 2;
                int bitOffset = (index & 3) << 1;

                byte prev = (byte)((_mask[byteIdx] >> bitOffset) & 3);
                if (prev != targetVal)
                {
                    if (prev == 0) _discoveredColumnCount++;
                    _mask[byteIdx] = (byte)((_mask[byteIdx] & ~(3 << bitOffset)) | (targetVal << bitOffset));
                }

                if (markActive && prev != (byte)ColumnDiscoveryState.ActiveLineOfSight && _activeColumnCount < _activeColumnIndices.Length)
                {
                    _activeColumnIndices[_activeColumnCount++] = index;
                }
            }
        }
    }

    /// <summary>
    /// Batch-reveals an array or span of unit vision circles across 60Hz/10Hz discrete ticks.
    /// Guarantees 0-byte steady-state GC allocation.
    /// </summary>
    public void RevealVisionCircles(ReadOnlySpan<UnitVisionCircle> circles, bool demotePreviousActive = true)
    {
        if (demotePreviousActive)
        {
            DemoteActiveToExplored();
        }

        for (int i = 0; i < circles.Length; i++)
        {
            ref readonly var circle = ref circles[i];
            RevealVisionCircle(circle.CenterWorldX, circle.CenterWorldZ, circle.RadiusMeters, markActive: true);
        }
    }

    /// <summary>
    /// Checks whether the column at (worldX, worldZ) has been discovered (either ExploredFog or ActiveLineOfSight).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsDiscovered(int worldX, int worldZ)
    {
        return GetState(worldX, worldZ) != ColumnDiscoveryState.Undiscovered;
    }

    /// <summary>
    /// Checks whether the column at (worldX, worldZ) is currently illuminated by active line-of-sight.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsActive(int worldX, int worldZ)
    {
        return GetState(worldX, worldZ) == ColumnDiscoveryState.ActiveLineOfSight;
    }

    /// <summary>
    /// Reveals all columns across the bitmask.
    /// </summary>
    public void RevealAll()
    {
        _mask.AsSpan().Fill(0xAA); // Binary 10101010 = 2 in all 4 slots (ActiveLineOfSight)
        _discoveredColumnCount = TotalColumns;
        _activeColumnCount = 0;
    }

    /// <summary>
    /// Resets all columns to Undiscovered pitch-black fog.
    /// </summary>
    public void Reset()
    {
        _mask.AsSpan().Clear();
        _discoveredColumnCount = 0;
        _activeColumnCount = 0;
    }
}
