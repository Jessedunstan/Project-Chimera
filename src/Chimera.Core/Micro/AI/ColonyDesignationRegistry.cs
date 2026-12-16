using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Micro.AI;

/// <summary>
/// Status of a designated architect task in the colony registry.
/// </summary>
public enum DesignationState : byte
{
    Unassigned = 0,
    Claimed = 1,
    InProgress = 2,
    Completed = 3
}

/// <summary>
/// Type of colony designated volume zone (Farm Plot, Food Stockpile, Mineral Stockpile).
/// </summary>
public enum ColonyZoneKind : byte
{
    None = 0,
    FarmPlotPlumpHelmet = 1,
    FoodStockpile = 2,
    MineralStoneStockpile = 3,
    GeneralStorage = 4
}

/// <summary>
/// Represents a single tracked architect designation in the colony registry.
/// Unmanaged 32-byte blittable struct.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ColonyDesignationEntry
{
    public ArchitectDesignationOrder Order;
    public DesignationState State;
    public byte ClaimedPawnId;
    public ushort ClaimTick;
    public float Progress; // 0.0 to 1.0 (mining/felling progress)

    public bool IsActive => State != DesignationState.Completed;

    public ColonyDesignationEntry(ArchitectDesignationOrder order)
    {
        Order = order;
        State = DesignationState.Unassigned;
        ClaimedPawnId = 0;
        ClaimTick = 0;
        Progress = 0.0f;
    }
}

/// <summary>
/// Represents a 3D colony zone (Dwarf Fortress / RimWorld style Farm Plot or Stockpile).
/// Unmanaged 32-byte struct.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ColonyZoneBounds
{
    public ushort ZoneId;
    public ColonyZoneKind Kind;
    public short MinX;
    public short MinY;
    public short MinZ;
    public short MaxX;
    public short MaxY;
    public short MaxZ;
    public ushort ItemCapacity;
    public ushort StoredCount;

    public int Volume => Math.Max(0, MaxX - MinX + 1) * Math.Max(0, MaxY - MinY + 1) * Math.Max(0, MaxZ - MinZ + 1);

    public bool Contains(int x, int y, int z) =>
        x >= MinX && x <= MaxX &&
        y >= MinY && y <= MaxY &&
        z >= MinZ && z <= MaxZ;
}

/// <summary>
/// Zero-allocation, high-performance Dwarf Fortress / RimWorld Colony Designation & Job Dispatching Registry.
/// Manages up to <see cref="MaxDesignations"/> concurrent architect tasks and up to <see cref="MaxZones"/> colony zones.
/// Pure C# Core, 60Hz deterministic, zero steady-state heap allocations.
/// </summary>
public sealed class ColonyDesignationRegistry
{
    public const int MaxDesignations = 1024;
    public const int MaxZones = 64;

    private readonly ColonyDesignationEntry[] _entries = new ColonyDesignationEntry[MaxDesignations];
    private int _entryCount = 0;

    private readonly ColonyZoneBounds[] _zones = new ColonyZoneBounds[MaxZones];
    private int _zoneCount = 0;
    private ushort _nextZoneId = 1;

    public int ActiveDesignationCount => _entryCount;
    public int ActiveZoneCount => _zoneCount;

    public ReadOnlySpan<ColonyDesignationEntry> Entries => _entries.AsSpan(0, _entryCount);
    public ReadOnlySpan<ColonyZoneBounds> Zones => _zones.AsSpan(0, _zoneCount);

    /// <summary>
    /// Resets all designations and zones.
    /// </summary>
    public void Clear()
    {
        _entryCount = 0;
        _zoneCount = 0;
        Array.Clear(_entries, 0, _entries.Length);
        Array.Clear(_zones, 0, _zones.Length);
    }

    /// <summary>
    /// Adds a single designation order if space permits and no order exists at the target.
    /// </summary>
    public bool AddDesignation(in ArchitectDesignationOrder order)
    {
        if (_entryCount >= MaxDesignations) return false;

        // Duplicate check
        for (int i = 0; i < _entryCount; i++)
        {
            ref readonly var existing = ref _entries[i];
            if (existing.Order.TargetX == order.TargetX &&
                existing.Order.TargetY == order.TargetY &&
                existing.Order.TargetZ == order.TargetZ)
            {
                // Already designated at this voxel
                return false;
            }
        }

        _entries[_entryCount++] = new ColonyDesignationEntry(order);
        return true;
    }

    /// <summary>
    /// Batch designates all voxels within a 3D bounding box volume [min, max].
    /// Automatically normalizes bounds.
    /// </summary>
    public int DesignateVolume(
        int x1, int y1, int z1,
        int x2, int y2, int z2,
        PawnJobKind kind,
        MaterialId buildMaterial = MaterialId.None)
    {
        int minX = Math.Min(x1, x2);
        int maxX = Math.Max(x1, x2);
        int minY = Math.Min(y1, y2);
        int maxY = Math.Max(y1, y2);
        int minZ = Math.Min(z1, z2);
        int maxZ = Math.Max(z1, z2);

        int added = 0;
        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    if (_entryCount >= MaxDesignations)
                    {
                        return added;
                    }

                    var order = new ArchitectDesignationOrder(kind, x, y, z, buildMaterial);
                    if (AddDesignation(in order))
                    {
                        added++;
                    }
                }
            }
        }

        return added;
    }

    /// <summary>
    /// Cancels and removes all designations within a 3D bounding box volume [min, max].
    /// </summary>
    public int CancelVolume(int x1, int y1, int z1, int x2, int y2, int z2)
    {
        int minX = Math.Min(x1, x2);
        int maxX = Math.Max(x1, x2);
        int minY = Math.Min(y1, y2);
        int maxY = Math.Max(y1, y2);
        int minZ = Math.Min(z1, z2);
        int maxZ = Math.Max(z1, z2);

        int removed = 0;
        for (int i = _entryCount - 1; i >= 0; i--)
        {
            ref readonly var entry = ref _entries[i];
            int tx = entry.Order.TargetX;
            int ty = entry.Order.TargetY;
            int tz = entry.Order.TargetZ;

            if (tx >= minX && tx <= maxX &&
                ty >= minY && ty <= maxY &&
                tz >= minZ && tz <= maxZ)
            {
                RemoveAt(i);
                removed++;
            }
        }

        return removed;
    }

    /// <summary>
    /// Removes a designation at (x, y, z) when completed or mined.
    /// Fast swap-with-last (0 heap allocation).
    /// </summary>
    public bool RemoveDesignation(int x, int y, int z, out ArchitectDesignationOrder removedOrder)
    {
        for (int i = 0; i < _entryCount; i++)
        {
            if (_entries[i].Order.TargetX == x &&
                _entries[i].Order.TargetY == y &&
                _entries[i].Order.TargetZ == z)
            {
                removedOrder = _entries[i].Order;
                RemoveAt(i);
                return true;
            }
        }

        removedOrder = default;
        return false;
    }

    /// <summary>
    /// Claims the nearest unassigned order matching <paramref name="kind"/> within <paramref name="maxRange"/> meters of <paramref name="pawnPos"/>.
    /// </summary>
    public bool TryClaimNearestOrder(
        Vector3 pawnPos,
        byte pawnId,
        float maxRange,
        PawnJobKind kindFilter,
        out ArchitectDesignationOrder claimedOrder)
    {
        float bestDistSq = maxRange * maxRange;
        int bestIdx = -1;

        for (int i = 0; i < _entryCount; i++)
        {
            ref readonly var entry = ref _entries[i];
            if (entry.State != DesignationState.Unassigned) continue;

            if (kindFilter != PawnJobKind.Idle && entry.Order.JobKind != kindFilter)
            {
                continue;
            }

            float dx = entry.Order.TargetX + 0.5f - pawnPos.X;
            float dy = entry.Order.TargetY + 0.5f - pawnPos.Y;
            float dz = entry.Order.TargetZ + 0.5f - pawnPos.Z;
            float distSq = dx * dx + dy * dy + dz * dz;

            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestIdx = i;
            }
        }

        if (bestIdx >= 0)
        {
            _entries[bestIdx].State = DesignationState.Claimed;
            _entries[bestIdx].ClaimedPawnId = pawnId;
            claimedOrder = _entries[bestIdx].Order;
            return true;
        }

        claimedOrder = default;
        return false;
    }

    /// <summary>
    /// Releases a claimed order back to Unassigned if a pawn is interrupted.
    /// </summary>
    public bool ReleaseClaim(in ArchitectDesignationOrder order)
    {
        for (int i = 0; i < _entryCount; i++)
        {
            if (_entries[i].Order.TargetX == order.TargetX &&
                _entries[i].Order.TargetY == order.TargetY &&
                _entries[i].Order.TargetZ == order.TargetZ)
            {
                _entries[i].State = DesignationState.Unassigned;
                _entries[i].ClaimedPawnId = 0;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Updates the work progress (0.0 to 1.0) on an active designation.
    /// </summary>
    public void UpdateProgress(in ArchitectDesignationOrder order, float progress)
    {
        for (int i = 0; i < _entryCount; i++)
        {
            if (_entries[i].Order.TargetX == order.TargetX &&
                _entries[i].Order.TargetY == order.TargetY &&
                _entries[i].Order.TargetZ == order.TargetZ)
            {
                _entries[i].Progress = Math.Clamp(progress, 0.0f, 1.0f);
                _entries[i].State = DesignationState.InProgress;
                return;
            }
        }
    }

    /// <summary>
    /// Creates or updates a colony zone (Farm Plot or Stockpile).
    /// </summary>
    public ushort CreateZone(
        int x1, int y1, int z1,
        int x2, int y2, int z2,
        ColonyZoneKind kind,
        ushort capacity = 64)
    {
        if (_zoneCount >= MaxZones) return 0;

        ushort id = _nextZoneId++;
        var zone = new ColonyZoneBounds
        {
            ZoneId = id,
            Kind = kind,
            MinX = (short)Math.Min(x1, x2),
            MaxX = (short)Math.Max(x1, x2),
            MinY = (short)Math.Min(y1, y2),
            MaxY = (short)Math.Max(y1, y2),
            MinZ = (short)Math.Min(z1, z2),
            MaxZ = (short)Math.Max(z1, z2),
            ItemCapacity = capacity,
            StoredCount = 0
        };

        _zones[_zoneCount++] = zone;
        return id;
    }

    /// <summary>
    /// Deletes a colony zone by its unique ID.
    /// </summary>
    public bool RemoveZone(ushort zoneId)
    {
        for (int i = 0; i < _zoneCount; i++)
        {
            if (_zones[i].ZoneId == zoneId)
            {
                _zones[i] = _zones[_zoneCount - 1];
                _zones[_zoneCount - 1] = default;
                _zoneCount--;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Reads the entry at <paramref name="index"/> without heap allocation.
    /// </summary>
    public bool TryGetEntry(int index, out ColonyDesignationEntry entry)
    {
        if ((uint)index >= (uint)_entryCount)
        {
            entry = default;
            return false;
        }

        entry = _entries[index];
        return true;
    }

    /// <summary>
    /// Updates an entry's state and claimed pawn slot by order coordinates without heap allocation.
    /// </summary>
    public bool TrySetOrderState(in ArchitectDesignationOrder order, DesignationState state, byte pawnId, ushort tick)
    {
        for (int i = 0; i < _entryCount; i++)
        {
            if (_entries[i].Order.TargetX == order.TargetX &&
                _entries[i].Order.TargetY == order.TargetY &&
                _entries[i].Order.TargetZ == order.TargetZ)
            {
                _entries[i].State = state;
                _entries[i].ClaimedPawnId = pawnId;
                _entries[i].ClaimTick = tick;
                if (state == DesignationState.Completed)
                {
                    _entries[i].Progress = 1.0f;
                }
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Counts entries matching <paramref name="state"/> with zero allocations.
    /// </summary>
    public int CountByState(DesignationState state)
    {
        int count = 0;
        for (int i = 0; i < _entryCount; i++)
        {
            if (_entries[i].State == state) count++;
        }
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RemoveAt(int index)
    {
        _entries[index] = _entries[_entryCount - 1];
        _entries[_entryCount - 1] = default;
        _entryCount--;
    }
}
