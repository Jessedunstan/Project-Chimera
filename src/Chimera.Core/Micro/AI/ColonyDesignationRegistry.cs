using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Micro.AI;

/// <summary>
/// Settlement architectural and ecological domain for multi-settlement Commander [V] routing.
/// </summary>
public enum SettlementDomain : byte
{
    DwarvenFortress = 0,
    ElvenCanopy = 1,
    SkyIsland = 2
}

/// <summary>
/// Unified Commander [V] directive kind shared across Dwarven fortresses, Elven canopies, and Sky Islands.
/// </summary>
public enum UnifiedCommanderOrderKind : byte
{
    None = 0,
    Build = 1,
    Dig = 2,
    Harvest = 3,
    SongShape = 4,
    Tend = 5,
    ClearSilt = 6,
    FellFlora = 7,
    Haul = 8
}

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
/// Type of colony designated volume zone (Farm Plot, Food Stockpile, Mineral Stockpile, Canopy/Sky zones).
/// </summary>
public enum ColonyZoneKind : byte
{
    None = 0,
    FarmPlotPlumpHelmet = 1,
    FoodStockpile = 2,
    MineralStoneStockpile = 3,
    GeneralStorage = 4,
    ElvenTalanZone = 5,
    ElvenCanopyGrove = 6,
    SkyIslandDockZone = 7
}

/// <summary>
/// Represents a registered settlement bounding volume for automatic multi-settlement domain routing.
/// Unmanaged blittable struct.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SettlementDomainRegion
{
    public ushort SettlementId;
    public SettlementDomain Domain;
    public byte IsActive;
    public int MinX;
    public int MinY;
    public int MinZ;
    public int MaxX;
    public int MaxY;
    public int MaxZ;
    public int HubX;
    public int HubY;
    public int HubZ;

    public readonly bool Contains(int x, int y, int z) =>
        IsActive != 0 &&
        x >= MinX && x <= MaxX &&
        y >= MinY && y <= MaxY &&
        z >= MinZ && z <= MaxZ;
}

/// <summary>
/// Represents a single tracked architect designation in the colony registry.
/// Unmanaged blittable struct.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ColonyDesignationEntry
{
    public ArchitectDesignationOrder Order;
    public DesignationState State;
    public byte ClaimedPawnId;
    public ushort ClaimTick;
    public float Progress; // 0.0 to 1.0 (mining/felling/song-shaping progress)
    public SettlementDomain Domain;
    public UnifiedCommanderOrderKind UnifiedKind;
    public ushort SettlementId;

    public bool IsActive => State != DesignationState.Completed;

    public ColonyDesignationEntry(ArchitectDesignationOrder order)
        : this(order, SettlementDomain.DwarvenFortress, MapFromJobKind(order.JobKind), 0)
    {
    }

    public ColonyDesignationEntry(
        ArchitectDesignationOrder order,
        SettlementDomain domain,
        UnifiedCommanderOrderKind unifiedKind = UnifiedCommanderOrderKind.None,
        ushort settlementId = 0)
    {
        Order = order;
        State = DesignationState.Unassigned;
        ClaimedPawnId = 0;
        ClaimTick = 0;
        Progress = 0.0f;
        Domain = domain;
        UnifiedKind = unifiedKind == UnifiedCommanderOrderKind.None ? MapFromJobKind(order.JobKind) : unifiedKind;
        SettlementId = settlementId;
    }

    public static UnifiedCommanderOrderKind MapFromJobKind(PawnJobKind jobKind) => jobKind switch
    {
        PawnJobKind.ConstructStructure => UnifiedCommanderOrderKind.Build,
        PawnJobKind.MineVoxel or PawnJobKind.SmoothRock => UnifiedCommanderOrderKind.Dig,
        PawnJobKind.HarvestCrop or PawnJobKind.ForageFood => UnifiedCommanderOrderKind.Harvest,
        PawnJobKind.ClearSilt => UnifiedCommanderOrderKind.ClearSilt,
        PawnJobKind.FellFlora => UnifiedCommanderOrderKind.FellFlora,
        PawnJobKind.HaulToStockpile => UnifiedCommanderOrderKind.Haul,
        _ => UnifiedCommanderOrderKind.None
    };

    public static PawnJobKind MapToJobKind(UnifiedCommanderOrderKind unifiedKind) => unifiedKind switch
    {
        UnifiedCommanderOrderKind.Build or UnifiedCommanderOrderKind.SongShape or UnifiedCommanderOrderKind.Tend => PawnJobKind.ConstructStructure,
        UnifiedCommanderOrderKind.Dig => PawnJobKind.MineVoxel,
        UnifiedCommanderOrderKind.Harvest => PawnJobKind.HarvestCrop,
        UnifiedCommanderOrderKind.ClearSilt => PawnJobKind.ClearSilt,
        UnifiedCommanderOrderKind.FellFlora => PawnJobKind.FellFlora,
        UnifiedCommanderOrderKind.Haul => PawnJobKind.HaulToStockpile,
        _ => PawnJobKind.Idle
    };
}

/// <summary>
/// Represents a 3D colony zone (Dwarf Fortress / RimWorld style Farm Plot or Stockpile).
/// Unmanaged blittable struct.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ColonyZoneBounds
{
    public ushort ZoneId;
    public ColonyZoneKind Kind;
    public SettlementDomain Domain;
    public short MinX;
    public short MinY;
    public short MinZ;
    public short MaxX;
    public short MaxY;
    public short MaxZ;
    public ushort ItemCapacity;
    public ushort StoredCount;
    public ushort SettlementId;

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
    public const int MaxSettlements = 16;

    private readonly ColonyDesignationEntry[] _entries = new ColonyDesignationEntry[MaxDesignations];
    private int _entryCount = 0;

    private readonly ColonyZoneBounds[] _zones = new ColonyZoneBounds[MaxZones];
    private int _zoneCount = 0;
    private ushort _nextZoneId = 1;

    private readonly SettlementDomainRegion[] _regions = new SettlementDomainRegion[MaxSettlements];
    private int _regionCount = 0;
    private ushort _nextSettlementId = 1;

    public int ActiveDesignationCount => _entryCount;
    public int ActiveZoneCount => _zoneCount;
    public int ActiveSettlementCount => _regionCount;

    public ReadOnlySpan<ColonyDesignationEntry> Entries => _entries.AsSpan(0, _entryCount);
    public ReadOnlySpan<ColonyZoneBounds> Zones => _zones.AsSpan(0, _zoneCount);
    public ReadOnlySpan<SettlementDomainRegion> SettlementRegions => _regions.AsSpan(0, _regionCount);

    /// <summary>
    /// Resets all designations, zones, and settlement regions.
    /// </summary>
    public void Clear()
    {
        _entryCount = 0;
        _zoneCount = 0;
        _regionCount = 0;
        Array.Clear(_entries, 0, _entries.Length);
        Array.Clear(_zones, 0, _zones.Length);
        Array.Clear(_regions, 0, _regions.Length);
    }

    /// <summary>
    /// Registers a 3D bounding volume for a settlement domain so Commander [V] orders can route automatically.
    /// </summary>
    public ushort RegisterSettlementRegion(
        SettlementDomain domain,
        int minX, int minY, int minZ,
        int maxX, int maxY, int maxZ,
        int hubX = 0, int hubY = 0, int hubZ = 0)
    {
        if (_regionCount >= MaxSettlements) return 0;

        ushort id = _nextSettlementId++;
        int nMinX = Math.Min(minX, maxX);
        int nMaxX = Math.Max(minX, maxX);
        int nMinY = Math.Min(minY, maxY);
        int nMaxY = Math.Max(minY, maxY);
        int nMinZ = Math.Min(minZ, maxZ);
        int nMaxZ = Math.Max(minZ, maxZ);

        _regions[_regionCount++] = new SettlementDomainRegion
        {
            SettlementId = id,
            Domain = domain,
            IsActive = 1,
            MinX = nMinX,
            MinY = nMinY,
            MinZ = nMinZ,
            MaxX = nMaxX,
            MaxY = nMaxY,
            MaxZ = nMaxZ,
            HubX = hubX == 0 && hubY == 0 && hubZ == 0 ? (nMinX + nMaxX) / 2 : hubX,
            HubY = hubX == 0 && hubY == 0 && hubZ == 0 ? nMinY : hubY,
            HubZ = hubX == 0 && hubY == 0 && hubZ == 0 ? (nMinZ + nMaxZ) / 2 : hubZ
        };
        return id;
    }

    /// <summary>
    /// Unregisters a settlement region by ID.
    /// </summary>
    public bool RemoveSettlementRegion(ushort settlementId)
    {
        for (int i = 0; i < _regionCount; i++)
        {
            if (_regions[i].SettlementId == settlementId)
            {
                _regions[i] = _regions[_regionCount - 1];
                _regions[_regionCount - 1] = default;
                _regionCount--;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Resolves which settlement domain owns world coordinate (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>).
    /// Defaults to <see cref="SettlementDomain.DwarvenFortress"/> if no registered canopy or sky-island region matches.
    /// </summary>
    public SettlementDomain ResolveDomainAt(int x, int y, int z, out ushort settlementId)
    {
        for (int i = 0; i < _regionCount; i++)
        {
            if (_regions[i].Contains(x, y, z))
            {
                settlementId = _regions[i].SettlementId;
                return _regions[i].Domain;
            }
        }

        settlementId = 0;
        return SettlementDomain.DwarvenFortress;
    }

    /// <summary>
    /// Adds a single designation order if space permits and no order exists at the target.
    /// </summary>
    public bool AddDesignation(in ArchitectDesignationOrder order) =>
        AddDesignation(in order, ResolveDomainAt(order.TargetX, order.TargetY, order.TargetZ, out ushort sid), ColonyDesignationEntry.MapFromJobKind(order.JobKind), sid);

    /// <summary>
    /// Adds a single designation order explicitly tagged with a <see cref="SettlementDomain"/> and <see cref="UnifiedCommanderOrderKind"/>.
    /// </summary>
    public bool AddDesignation(
        in ArchitectDesignationOrder order,
        SettlementDomain domain,
        UnifiedCommanderOrderKind unifiedKind = UnifiedCommanderOrderKind.None,
        ushort settlementId = 0)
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

        _entries[_entryCount++] = new ColonyDesignationEntry(order, domain, unifiedKind, settlementId);
        return true;
    }

    /// <summary>
    /// Submits a unified Commander [V] 3D order for an explicit <see cref="SettlementDomain"/>.
    /// </summary>
    public bool AddUnifiedDesignation(
        UnifiedCommanderOrderKind unifiedKind,
        int x, int y, int z,
        SettlementDomain domain,
        MaterialId buildMaterial = MaterialId.None,
        ushort settlementId = 0)
    {
        MaterialId mat = ResolveMaterialForUnifiedOrder(unifiedKind, domain, buildMaterial);
        var order = new ArchitectDesignationOrder(ColonyDesignationEntry.MapToJobKind(unifiedKind), x, y, z, mat);
        return AddDesignation(in order, domain, unifiedKind, settlementId);
    }

    /// <summary>
    /// Submits a unified Commander [V] 3D order and automatically routes it to the settlement domain owning (x, y, z).
    /// </summary>
    public bool AddUnifiedDesignationAutoDomain(
        UnifiedCommanderOrderKind unifiedKind,
        int x, int y, int z,
        MaterialId buildMaterial = MaterialId.None)
    {
        SettlementDomain domain = ResolveDomainAt(x, y, z, out ushort settlementId);
        return AddUnifiedDesignation(unifiedKind, x, y, z, domain, buildMaterial, settlementId);
    }

    /// <summary>
    /// Batch designates a 3D bounding volume for a specific <see cref="SettlementDomain"/> and <see cref="UnifiedCommanderOrderKind"/>.
    /// </summary>
    public int DesignateUnifiedVolume(
        int x1, int y1, int z1,
        int x2, int y2, int z2,
        UnifiedCommanderOrderKind unifiedKind,
        SettlementDomain domain,
        MaterialId buildMaterial = MaterialId.None,
        ushort settlementId = 0)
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
                    if (_entryCount >= MaxDesignations) return added;
                    if (AddUnifiedDesignation(unifiedKind, x, y, z, domain, buildMaterial, settlementId))
                    {
                        added++;
                    }
                }
            }
        }

        return added;
    }

    private static MaterialId ResolveMaterialForUnifiedOrder(UnifiedCommanderOrderKind kind, SettlementDomain domain, MaterialId requested)
    {
        if (requested != MaterialId.None) return requested;
        if (kind == UnifiedCommanderOrderKind.SongShape) return MaterialId.WoodRedwood;
        if (kind == UnifiedCommanderOrderKind.Tend) return MaterialId.FloraLeaves;
        if (kind == UnifiedCommanderOrderKind.Build && domain == SettlementDomain.ElvenCanopy) return MaterialId.WoodRedwood;
        if (kind == UnifiedCommanderOrderKind.Build && domain == SettlementDomain.SkyIsland) return MaterialId.RockMarble;
        return MaterialId.None;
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
    /// Claims the nearest unassigned order matching <paramref name="domain"/> and <paramref name="kindFilter"/> within <paramref name="maxRange"/> meters.
    /// </summary>
    public bool TryClaimNearestOrderForDomain(
        Vector3 pawnPos,
        byte pawnId,
        float maxRange,
        SettlementDomain domain,
        PawnJobKind kindFilter,
        out ArchitectDesignationOrder claimedOrder,
        out UnifiedCommanderOrderKind unifiedKind)
    {
        float bestDistSq = maxRange * maxRange;
        int bestIdx = -1;

        for (int i = 0; i < _entryCount; i++)
        {
            ref readonly var entry = ref _entries[i];
            if (entry.State != DesignationState.Unassigned || entry.Domain != domain) continue;
            if (kindFilter != PawnJobKind.Idle && entry.Order.JobKind != kindFilter) continue;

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
            unifiedKind = _entries[bestIdx].UnifiedKind;
            return true;
        }

        claimedOrder = default;
        unifiedKind = UnifiedCommanderOrderKind.None;
        return false;
    }

    /// <summary>
    /// Claims the nearest unassigned order matching <paramref name="domain"/> and <paramref name="unifiedFilter"/> (or any unified kind when <see cref="UnifiedCommanderOrderKind.None"/>).
    /// </summary>
    public bool TryClaimNearestUnifiedOrder(
        Vector3 pawnPos,
        byte pawnId,
        float maxRange,
        SettlementDomain domain,
        UnifiedCommanderOrderKind unifiedFilter,
        out ColonyDesignationEntry claimedEntry)
    {
        float bestDistSq = maxRange * maxRange;
        int bestIdx = -1;

        for (int i = 0; i < _entryCount; i++)
        {
            ref readonly var entry = ref _entries[i];
            if (entry.State != DesignationState.Unassigned || entry.Domain != domain) continue;
            if (unifiedFilter != UnifiedCommanderOrderKind.None && entry.UnifiedKind != unifiedFilter) continue;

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
            claimedEntry = _entries[bestIdx];
            return true;
        }

        claimedEntry = default;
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
        SettlementDomain domain = kind is ColonyZoneKind.ElvenTalanZone or ColonyZoneKind.ElvenCanopyGrove
            ? SettlementDomain.ElvenCanopy
            : kind == ColonyZoneKind.SkyIslandDockZone
                ? SettlementDomain.SkyIsland
                : ResolveDomainAt((x1 + x2) / 2, (y1 + y2) / 2, (z1 + z2) / 2, out _);
        return CreateZone(x1, y1, z1, x2, y2, z2, kind, domain, capacity, settlementId: 0);
    }

    /// <summary>
    /// Creates or updates a colony zone tagged with an explicit <see cref="SettlementDomain"/>.
    /// </summary>
    public ushort CreateZone(
        int x1, int y1, int z1,
        int x2, int y2, int z2,
        ColonyZoneKind kind,
        SettlementDomain domain,
        ushort capacity = 64,
        ushort settlementId = 0)
    {
        if (_zoneCount >= MaxZones) return 0;

        ushort id = _nextZoneId++;
        var zone = new ColonyZoneBounds
        {
            ZoneId = id,
            Kind = kind,
            Domain = domain,
            MinX = (short)Math.Min(x1, x2),
            MaxX = (short)Math.Max(x1, x2),
            MinY = (short)Math.Min(y1, y2),
            MaxY = (short)Math.Max(y1, y2),
            MinZ = (short)Math.Min(z1, z2),
            MaxZ = (short)Math.Max(z1, z2),
            ItemCapacity = capacity,
            StoredCount = 0,
            SettlementId = settlementId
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

    /// <summary>
    /// Counts active entries belonging to <paramref name="domain"/> with zero allocations.
    /// </summary>
    public int CountByDomain(SettlementDomain domain)
    {
        int count = 0;
        for (int i = 0; i < _entryCount; i++)
        {
            if (_entries[i].IsActive && _entries[i].Domain == domain) count++;
        }
        return count;
    }

    /// <summary>
    /// Counts active entries matching <paramref name="domain"/> and <paramref name="kind"/> with zero allocations.
    /// </summary>
    public int CountByDomainAndKind(SettlementDomain domain, UnifiedCommanderOrderKind kind)
    {
        int count = 0;
        for (int i = 0; i < _entryCount; i++)
        {
            if (_entries[i].IsActive && _entries[i].Domain == domain && _entries[i].UnifiedKind == kind) count++;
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
