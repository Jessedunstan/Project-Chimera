using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.History;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Portals;

/// <summary>
/// Progression stage for the day-one birth <see cref="OriginPortal"/> and age-16 relative meeting quest (REQ-PRT-02).
/// </summary>
public enum OriginPortalQuestStage : byte
{
    Inactive = 0,
    OpenedNearBirthplace = 1,
    RelativeAwaitingAtAgeBond = 2,
    RelativeMetQuestComplete = 3
}

/// <summary>
/// Family relation of the nearest relative waiting at the player's <see cref="OriginPortal"/> at age 16.
/// </summary>
public enum OriginRelativeRelation : byte
{
    ElderSibling = 0,
    Parent = 1,
    AuntOrUncle = 2,
    ClanElder = 3
}

/// <summary>
/// Birthplace day-one origin portal state (REQ-PRT-02).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct OriginPortal
{
    public uint PortalId;
    public ulong OwnerPlayerId;
    public Vector3 BirthplacePosition;
    public Vector3 PortalPosition;
    public ulong OpenedOnTick;
    public int ColumnSlotIndex;
    public OriginPortalQuestStage QuestStage;
    public bool IsOpen;
}

/// <summary>
/// Nearest relative NPC awaiting the player at the <see cref="OriginPortal"/> when reaching <c>AgeBond</c> (16).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct OriginRelativeState
{
    public ulong EntityId;
    public OriginRelativeRelation Relation;
    public Vector3 Position;
    public bool IsPresentAtPortal;
    public bool HasMetPlayer;
    public ulong MetOnTick;
    public FixedString64 Name;
}

/// <summary>
/// Bonded NPC or friended player granted cross-traversal rights through each other's portals.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct PortalTraversalBond
{
    public ulong EntityId;
    public ulong LinkedOwnerId;
    public bool IsBondedNpc;
    public bool IsFriendedPlayer;
    public bool IsActive;
    public FixedString64 Label;
}

/// <summary>
/// Vertical portal housing slot inside the towering <see cref="CentralPortalColumn"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CentralColumnPortalSlot
{
    public int SlotIndex;
    public uint PortalId;
    public ulong OwnerId;
    public Vector3 WorldPosition;
    public bool IsOriginPortal;
    public bool IsOccupied;
}

/// <summary>
/// Towering central-map vertical column housing all world portals.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct CentralPortalColumn
{
    public Vector3 Center;
    public float BaseY;
    public float TopY;
    public float ColumnRadiusMeters;
    public int TotalSlots;
    public int HousedPortalCount;
}

/// <summary>
/// 2 km protected sanctuary zone enclosing the <see cref="CentralPortalColumn"/>:
/// strictly indestructible, non-editable, and zero damage.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ProtectedPortalZone
{
    public Vector3 Center;
    public float RadiusMeters; // Canonical 2000.0f (2 km)
    public bool IsIndestructible;
    public bool IsNonEditable;
    public bool ZeroDamageEnforced;

    public readonly bool ContainsHorizontal(float x, float z)
    {
        float dx = x - Center.X;
        float dz = z - Center.Z;
        return (dx * dx + dz * dz) <= (RadiusMeters * RadiusMeters);
    }

    public readonly bool ContainsPoint(Vector3 point) => ContainsHorizontal(point.X, point.Z);

    public readonly bool CanModifyVoxel(int worldX, int worldY, int worldZ)
    {
        _ = worldY;
        return !(IsNonEditable && ContainsHorizontal(worldX + 0.5f, worldZ + 0.5f));
    }

    public readonly float FilterIncomingDamage(Vector3 targetPosition, float rawDamage)
    {
        if (ZeroDamageEnforced && ContainsPoint(targetPosition))
        {
            return 0.0f;
        }
        return rawDamage;
    }
}

/// <summary>
/// Lock-free unmanaged snapshot of the birth <see cref="OriginPortal"/>, <see cref="CentralPortalColumn"/>,
/// and 2 km <see cref="ProtectedPortalZone"/> state.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct OriginPortalAndColumnSnapshot
{
    public OriginPortal Origin;
    public OriginRelativeState Relative;
    public CentralPortalColumn Column;
    public ProtectedPortalZone ProtectedZone;
    public float AgeBondThreshold;
    public float CurrentAgeYears;
    public int BondedTraversalLinkCount;
    public bool HeroInsideProtectedZone;
    public bool HeroNearOriginPortal;
    public ulong BlockedEditAttempts;
    public float BlockedDamageTotal;
    public ulong MicroTick;
}

/// <summary>
/// Pure C# 60Hz deterministic engine for REQ-PRT-02:
/// - Day-one <see cref="OriginPortal"/> opened near the player's birthplace
/// - Age-16 (<c>AgeBond</c>) intro quest meeting the nearest relative at the origin portal
/// - Bonded NPC &amp; friended player cross-portal traversal registry
/// - Central map towering <see cref="CentralPortalColumn"/> inside a 2 km <see cref="ProtectedPortalZone"/>
///   (indestructible, non-editable, zero damage).
/// Zero Godot references; zero steady-state GC allocations.
/// </summary>
public sealed class OriginPortalAndColumnEngine
{
    public const float DefaultProtectedZoneRadiusMeters = 2000.0f; // 2 km protected zone
    public const float DefaultColumnHeightMeters = 128.0f;
    public const float DefaultColumnRadiusMeters = 6.0f;
    public const float OriginPortalInteractRadiusMeters = 4.5f;
    public const int MaxColumnSlots = 64;
    public const int MaxTraversalBonds = 64;

    private static readonly string[] RelativeNames =
    {
        "Kaelen of the Hearth",
        "Mirella Stoneward",
        "Toren Deepwatcher",
        "Sera Emberkin"
    };

    private readonly CentralColumnPortalSlot[] _columnSlots = new CentralColumnPortalSlot[MaxColumnSlots];
    private readonly PortalTraversalBond[] _traversalBonds = new PortalTraversalBond[MaxTraversalBonds];

    private DeterministicPrng _prng;
    private OriginPortal _originPortal;
    private OriginRelativeState _nearestRelative;
    private CentralPortalColumn _column;
    private ProtectedPortalZone _protectedZone;
    private float _ageBondThreshold = 16.0f;
    private float _currentAgeYears;
    private ulong _localPlayerId = 1UL;
    private ulong _blockedEditAttempts;
    private float _blockedDamageTotal;
    private bool _heroInsideProtectedZone;
    private bool _heroNearOriginPortal;

    public OriginPortal OriginPortal => _originPortal;
    public OriginRelativeState NearestRelative => _nearestRelative;
    public CentralPortalColumn Column => _column;
    public ProtectedPortalZone ProtectedZone => _protectedZone;

    public OriginPortalAndColumnEngine()
    {
        Reset(1337UL, 1UL, new Vector3(120.0f, 64.0f, -80.0f), new Vector3(0.0f, 64.0f, 0.0f), 16.0f);
    }

    public void Reset(
        ulong worldSeed,
        ulong localPlayerId,
        Vector3 birthplacePosition,
        Vector3 centralColumnBaseCenter,
        float ageBondThreshold = 16.0f,
        float protectedZoneRadiusMeters = DefaultProtectedZoneRadiusMeters)
    {
        ulong seed = worldSeed == 0 ? 1337UL : worldSeed;
        _prng = new DeterministicPrng(seed ^ 0x09161602UL);
        _localPlayerId = localPlayerId == 0 ? 1UL : localPlayerId;
        _ageBondThreshold = Math.Clamp(ageBondThreshold, 1.0f, 30.0f);
        _currentAgeYears = 0.0f;
        _blockedEditAttempts = 0;
        _blockedDamageTotal = 0.0f;
        _heroInsideProtectedZone = false;
        _heroNearOriginPortal = false;

        Array.Clear(_columnSlots, 0, _columnSlots.Length);
        Array.Clear(_traversalBonds, 0, _traversalBonds.Length);

        float clampedRadius = Math.Clamp(protectedZoneRadiusMeters, 500.0f, 8000.0f);
        _protectedZone = new ProtectedPortalZone
        {
            Center = centralColumnBaseCenter,
            RadiusMeters = clampedRadius,
            IsIndestructible = true,
            IsNonEditable = true,
            ZeroDamageEnforced = true
        };

        _column = new CentralPortalColumn
        {
            Center = centralColumnBaseCenter,
            BaseY = centralColumnBaseCenter.Y,
            TopY = centralColumnBaseCenter.Y + DefaultColumnHeightMeters,
            ColumnRadiusMeters = DefaultColumnRadiusMeters,
            TotalSlots = MaxColumnSlots,
            HousedPortalCount = 0
        };

        for (int i = 0; i < MaxColumnSlots; i++)
        {
            float spiralAngle = i * 0.65f;
            float y = centralColumnBaseCenter.Y + 4.0f + (i * 1.8f);
            float r = DefaultColumnRadiusMeters + 0.6f;
            _columnSlots[i] = new CentralColumnPortalSlot
            {
                SlotIndex = i,
                PortalId = 0,
                OwnerId = 0,
                WorldPosition = new Vector3(
                    centralColumnBaseCenter.X + MathF.Cos(spiralAngle) * r,
                    y,
                    centralColumnBaseCenter.Z + MathF.Sin(spiralAngle) * r),
                IsOriginPortal = false,
                IsOccupied = false
            };
        }

        // Day-one OriginPortal opens deterministically 8-12 m from birthplace
        float originAngle = _prng.NextFloat01() * MathF.Tau;
        float originDist = 8.0f + _prng.NextFloat01() * 4.0f;
        Vector3 portalPos = birthplacePosition + new Vector3(
            MathF.Cos(originAngle) * originDist,
            0.0f,
            MathF.Sin(originAngle) * originDist);

        _originPortal = new OriginPortal
        {
            PortalId = 10001u,
            OwnerPlayerId = _localPlayerId,
            BirthplacePosition = birthplacePosition,
            PortalPosition = portalPos,
            OpenedOnTick = 0UL,
            ColumnSlotIndex = 0,
            QuestStage = OriginPortalQuestStage.OpenedNearBirthplace,
            IsOpen = true
        };

        // House the OriginPortal in slot 0 of the CentralPortalColumn
        _columnSlots[0].PortalId = _originPortal.PortalId;
        _columnSlots[0].OwnerId = _localPlayerId;
        _columnSlots[0].IsOriginPortal = true;
        _columnSlots[0].IsOccupied = true;
        _column.HousedPortalCount = 1;

        int relIdx = _prng.Next(RelativeNames.Length);
        _nearestRelative = new OriginRelativeState
        {
            EntityId = 0x52454C0000000001UL ^ seed,
            Relation = (OriginRelativeRelation)relIdx,
            Position = portalPos + new Vector3(1.8f, 0.0f, 1.2f),
            IsPresentAtPortal = false,
            HasMetPlayer = false,
            MetOnTick = 0UL,
            Name = new FixedString64(RelativeNames[relIdx])
        };
    }

    /// <summary>
    /// Houses a portal from <see cref="AlienPhysicsPortalHubEngine"/> inside the towering <see cref="CentralPortalColumn"/>.
    /// </summary>
    public bool HousePortalInColumn(uint portalId, ulong ownerId, out int assignedSlot)
    {
        assignedSlot = -1;
        if (portalId == 0) return false;

        for (int i = 0; i < MaxColumnSlots; i++)
        {
            if (_columnSlots[i].IsOccupied && _columnSlots[i].PortalId == portalId)
            {
                assignedSlot = i;
                return true;
            }
        }

        for (int i = 0; i < MaxColumnSlots; i++)
        {
            if (!_columnSlots[i].IsOccupied)
            {
                _columnSlots[i].PortalId = portalId;
                _columnSlots[i].OwnerId = ownerId;
                _columnSlots[i].IsOriginPortal = false;
                _columnSlots[i].IsOccupied = true;
                _column.HousedPortalCount++;
                assignedSlot = i;
                return true;
            }
        }
        return false;
    }

    public bool RegisterBondedNpc(ulong npcEntityId, ulong ownerPlayerId, FixedString64 label)
    {
        return UpsertTraversalBond(npcEntityId, ownerPlayerId, isBondedNpc: true, isFriendedPlayer: false, label);
    }

    public bool RegisterFriendedPlayer(ulong friendPlayerId, ulong ownerPlayerId, FixedString64 label)
    {
        return UpsertTraversalBond(friendPlayerId, ownerPlayerId, isBondedNpc: false, isFriendedPlayer: true, label);
    }

    /// <summary>
    /// Returns true if <paramref name="travelerId"/> may traverse portals owned by <paramref name="portalOwnerId"/>.
    /// Bonded NPCs and friended players can traverse each other's portals (REQ-PRT-02).
    /// </summary>
    public bool CanTraverseOwnerPortal(ulong travelerId, ulong portalOwnerId)
    {
        if (travelerId == portalOwnerId || portalOwnerId == 0UL) return true;
        if (travelerId == _nearestRelative.EntityId && _nearestRelative.HasMetPlayer) return true;

        for (int i = 0; i < MaxTraversalBonds; i++)
        {
            ref readonly PortalTraversalBond b = ref _traversalBonds[i];
            if (!b.IsActive) continue;
            if (!b.IsBondedNpc && !b.IsFriendedPlayer) continue;
            if ((b.EntityId == travelerId && b.LinkedOwnerId == portalOwnerId) ||
                (b.EntityId == portalOwnerId && b.LinkedOwnerId == travelerId))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Enforces the 2 km <see cref="ProtectedPortalZone"/> non-editable / indestructible invariant.
    /// </summary>
    public bool TryEditVoxelInWorld(int worldX, int worldY, int worldZ)
    {
        if (!_protectedZone.CanModifyVoxel(worldX, worldY, worldZ))
        {
            _blockedEditAttempts++;
            return false;
        }
        return true;
    }

    /// <summary>
    /// Enforces zero damage inside the 2 km <see cref="ProtectedPortalZone"/>.
    /// </summary>
    public float EvaluateDamageAtPosition(Vector3 targetPos, float incomingDamage)
    {
        float effective = _protectedZone.FilterIncomingDamage(targetPos, incomingDamage);
        if (effective < incomingDamage)
        {
            _blockedDamageTotal += MathF.Max(0.0f, incomingDamage - effective);
        }
        return effective;
    }

    /// <summary>
    /// Attempts to complete the age-16 intro quest meeting the nearest relative at the <see cref="OriginPortal"/>.
    /// </summary>
    public bool TryCompleteRelativeMeeting(Vector3 heroPosition, ulong microTick)
    {
        if (_currentAgeYears < _ageBondThreshold) return false;
        if (!_nearestRelative.IsPresentAtPortal) return false;
        if (_nearestRelative.HasMetPlayer) return true;

        float distSq = Vector3.DistanceSquared(heroPosition, _originPortal.PortalPosition);
        float relDistSq = Vector3.DistanceSquared(heroPosition, _nearestRelative.Position);
        float maxR = OriginPortalInteractRadiusMeters * 1.5f;
        if (distSq > maxR * maxR && relDistSq > maxR * maxR)
        {
            return false;
        }

        _nearestRelative.HasMetPlayer = true;
        _nearestRelative.MetOnTick = microTick;
        _originPortal.QuestStage = OriginPortalQuestStage.RelativeMetQuestComplete;
        RegisterBondedNpc(_nearestRelative.EntityId, _localPlayerId, _nearestRelative.Name);
        return true;
    }

    public void StepMicroTick(ulong microTick, float currentAgeYears, Vector3 heroPosition)
    {
        _currentAgeYears = MathF.Max(0.0f, currentAgeYears);
        _heroInsideProtectedZone = _protectedZone.ContainsPoint(heroPosition);
        _heroNearOriginPortal = Vector3.DistanceSquared(heroPosition, _originPortal.PortalPosition) <=
                                (OriginPortalInteractRadiusMeters * OriginPortalInteractRadiusMeters);

        if (_originPortal.IsOpen &&
            _currentAgeYears >= _ageBondThreshold &&
            !_nearestRelative.HasMetPlayer)
        {
            _nearestRelative.IsPresentAtPortal = true;
            if (_originPortal.QuestStage < OriginPortalQuestStage.RelativeAwaitingAtAgeBond)
            {
                _originPortal.QuestStage = OriginPortalQuestStage.RelativeAwaitingAtAgeBond;
            }

            if (_heroNearOriginPortal)
            {
                _nearestRelative.HasMetPlayer = true;
                _nearestRelative.MetOnTick = microTick;
                _originPortal.QuestStage = OriginPortalQuestStage.RelativeMetQuestComplete;
                RegisterBondedNpc(_nearestRelative.EntityId, _localPlayerId, _nearestRelative.Name);
            }
        }
    }

    public int CopyColumnSlots(Span<CentralColumnPortalSlot> dest)
    {
        int count = Math.Min(MaxColumnSlots, dest.Length);
        _columnSlots.AsSpan(0, count).CopyTo(dest);
        return count;
    }

    public void CopySnapshotTo(ref OriginPortalAndColumnSnapshot dest, ulong microTick)
    {
        int bondCount = 0;
        for (int i = 0; i < MaxTraversalBonds; i++)
        {
            if (_traversalBonds[i].IsActive) bondCount++;
        }

        dest = new OriginPortalAndColumnSnapshot
        {
            Origin = _originPortal,
            Relative = _nearestRelative,
            Column = _column,
            ProtectedZone = _protectedZone,
            AgeBondThreshold = _ageBondThreshold,
            CurrentAgeYears = _currentAgeYears,
            BondedTraversalLinkCount = bondCount,
            HeroInsideProtectedZone = _heroInsideProtectedZone,
            HeroNearOriginPortal = _heroNearOriginPortal,
            BlockedEditAttempts = _blockedEditAttempts,
            BlockedDamageTotal = _blockedDamageTotal,
            MicroTick = microTick
        };
    }

    private bool UpsertTraversalBond(ulong entityId, ulong ownerId, bool isBondedNpc, bool isFriendedPlayer, FixedString64 label)
    {
        if (entityId == 0UL || ownerId == 0UL) return false;
        int freeSlot = -1;
        for (int i = 0; i < MaxTraversalBonds; i++)
        {
            if (_traversalBonds[i].IsActive)
            {
                if (_traversalBonds[i].EntityId == entityId && _traversalBonds[i].LinkedOwnerId == ownerId)
                {
                    _traversalBonds[i].IsBondedNpc |= isBondedNpc;
                    _traversalBonds[i].IsFriendedPlayer |= isFriendedPlayer;
                    if (!label.Equals(default)) _traversalBonds[i].Label = label;
                    return true;
                }
            }
            else if (freeSlot < 0)
            {
                freeSlot = i;
            }
        }

        if (freeSlot < 0) return false;
        _traversalBonds[freeSlot] = new PortalTraversalBond
        {
            EntityId = entityId,
            LinkedOwnerId = ownerId,
            IsBondedNpc = isBondedNpc,
            IsFriendedPlayer = isFriendedPlayer,
            IsActive = true,
            Label = label
        };
        return true;
    }
}
