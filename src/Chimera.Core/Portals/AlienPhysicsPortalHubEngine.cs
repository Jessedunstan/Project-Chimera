using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.History;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Portals;

/// <summary>
/// Altered physical laws inside a Midnight-Gospel-style alien universe portal (REQ-PRT-01).
/// </summary>
[Flags]
public enum AlienPhysicsLawFlags : ushort
{
    None = 0,
    InvertedGravity = 1 << 0,
    ElasticBounce = 1 << 1,
    LowFrictionSlide = 1 << 2,
    ViscousAirDrag = 1 << 3,
    RadialSwirl = 1 << 4,
    ZeroGravityDrift = 1 << 5,
    TimeDilation = 1 << 6
}

/// <summary>
/// Altered body form assumed by a traveler traversing an <see cref="AlienPhysicsPortal"/>.
/// </summary>
public enum AlienBodyForm : byte
{
    HumanoidDefault = 0,
    BouncingBall = 1,
    ElasticGelCube = 2,
    CrystallineGolem = 3,
    GlidingManta = 4
}

/// <summary>
/// Visibility and multiplayer publishing scope for portals in the <see cref="BookshelfPortalHub"/>.
/// </summary>
public enum PortalVisibilityScope : byte
{
    PrivateLocal = 0,
    FriendsOnly = 1,
    PublicServer = 2
}

/// <summary>
/// Origin provenance of an <see cref="AlienPhysicsPortal"/>.
/// </summary>
public enum PortalOriginKind : byte
{
    ProceduralWild = 0,
    CommunityCreated = 1,
    OriginBirth = 2
}

/// <summary>
/// Unmanaged physical law configuration applied while inside an alien portal dimension.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct AlienPhysicsRules
{
    public float GravityMetersPerSec2; // Positive = downward pull; negative = inverted upward pull
    public float Restitution01;        // Surface bounce factor [0..0.98]
    public float AirDragPerSec;        // Exponential air damping [0..4]
    public float FrictionCoeff;        // Ground contact friction [0.02..1.0]
    public float TimeScale;            // Simulation rate inside universe [0.25..2.0]
    public float SwirlAccelMps2;       // Lateral Coriolis swirl strength
    public AlienBodyForm BodyForm;
    public AlienPhysicsLawFlags LawFlags;
    public ulong BiomeSeed;
    public float PrimaryHueR;
    public float PrimaryHueG;
    public float PrimaryHueB;

    public static AlienPhysicsRules HomeStandard => new()
    {
        GravityMetersPerSec2 = 9.81f,
        Restitution01 = 0.0f,
        AirDragPerSec = 0.05f,
        FrictionCoeff = 0.85f,
        TimeScale = 1.0f,
        SwirlAccelMps2 = 0.0f,
        BodyForm = AlienBodyForm.HumanoidDefault,
        LawFlags = AlienPhysicsLawFlags.None,
        BiomeSeed = 0UL,
        PrimaryHueR = 0.35f,
        PrimaryHueG = 0.78f,
        PrimaryHueB = 1.0f
    };

    public static AlienPhysicsRules MidnightGospelBouncingBall(ulong seed) => new()
    {
        GravityMetersPerSec2 = -9.81f,
        Restitution01 = 0.88f,
        AirDragPerSec = 0.08f,
        FrictionCoeff = 0.14f,
        TimeScale = 1.15f,
        SwirlAccelMps2 = 1.4f,
        BodyForm = AlienBodyForm.BouncingBall,
        LawFlags = AlienPhysicsLawFlags.InvertedGravity | AlienPhysicsLawFlags.ElasticBounce | AlienPhysicsLawFlags.RadialSwirl,
        BiomeSeed = seed,
        PrimaryHueR = 0.96f,
        PrimaryHueG = 0.32f,
        PrimaryHueB = 0.84f
    };
}

/// <summary>
/// Unmanaged descriptor for an alien physics portal (wild, community-created, or published).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct AlienPhysicsPortal
{
    public uint PortalId;
    public PortalOriginKind Kind;
    public PortalVisibilityScope Visibility;
    public ulong AuthorEntityId;
    public Vector3 WorldPosition;
    public int BookshelfSlotIndex;
    public byte BookshelfTier;
    public byte BookshelfColumn;
    public AlienPhysicsRules Physics;
    public uint VisitCount;
    public ulong SpawnTick;
    public bool IsPublished;
    public bool IsActive;
    public FixedString64 Title;
    public FixedString64 ServerSlug;
}

/// <summary>
/// Interstellar-bookshelf-style hub slot linking a 3D shelf slot to a portal universe.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct BookshelfHubEntry
{
    public int SlotIndex;
    public uint PortalId;
    public byte Tier;
    public byte Column;
    public Vector3 LocalOffset;
    public float SpineColorR;
    public float SpineColorG;
    public float SpineColorB;
    public bool IsOccupied;
}

/// <summary>
/// Friend invitation record for collaborative portal traversal.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct PortalFriendInvite
{
    public uint InviteId;
    public uint PortalId;
    public ulong FromPlayerId;
    public ulong ToPlayerId;
    public ulong CreatedTick;
    public ulong ExpiresAtTick;
    public bool Accepted;
    public bool IsActive;
}

/// <summary>
/// Summary state of the Interstellar-style <see cref="BookshelfPortalHub"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct BookshelfPortalHub
{
    public Vector3 HubCenter;
    public int ShelfTierCount;
    public int ColumnsPerTier;
    public int TotalSlots;
    public int OccupiedSlotCount;
    public int SelectedSlotIndex;
}

/// <summary>
/// Lock-free snapshot of the alien physics portal &amp; bookshelf hub simulation state.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct AlienPhysicsPortalHubSnapshot
{
    public BookshelfPortalHub Hub;
    public uint ActivePortalId;
    public AlienPhysicsRules ActivePhysics;
    public int ActivePortalCount;
    public int WildPortalCount;
    public int CommunityPortalCount;
    public int PublishedPortalCount;
    public int PendingInviteCount;
    public uint TotalTraversals;
    public bool IsInAlienUniverse;
    public ulong MicroTick;
}

/// <summary>
/// Pure C# 60Hz deterministic engine for REQ-PRT-01:
/// Midnight-Gospel-style alien physics portals (inverted gravity, bouncing-ball bodies),
/// Interstellar-bookshelf-style portal hub, community portal authoring, friend invites, and public server publishing.
/// Zero Godot references; zero steady-state GC allocations.
/// </summary>
public sealed class AlienPhysicsPortalHubEngine
{
    public const int MaxPortals = 64;
    public const int ShelfTiers = 4;
    public const int ShelfColumns = 16;
    public const int MaxInvites = 32;
    public const int MaxFriends = 16;
    public const ulong WildSpawnIntervalTicks = 1800UL; // 30s at 60Hz
    public const ulong InviteLifetimeTicks = 216000UL;  // 1 hour at 60Hz

    private readonly AlienPhysicsPortal[] _portals = new AlienPhysicsPortal[MaxPortals];
    private readonly BookshelfHubEntry[] _bookshelfSlots = new BookshelfHubEntry[MaxPortals];
    private readonly PortalFriendInvite[] _invites = new PortalFriendInvite[MaxInvites];
    private readonly ulong[] _friendIds = new ulong[MaxFriends];

    private DeterministicPrng _prng;
    private ulong _worldSeed;
    private uint _nextPortalId = 1;
    private uint _nextInviteId = 1;
    private int _friendCount;
    private BookshelfPortalHub _hub;
    private uint _activePortalId;
    private AlienPhysicsRules _activePhysics = AlienPhysicsRules.HomeStandard;
    private uint _totalTraversals;
    private ulong _lastWildSpawnTick;

    public uint ActivePortalId => _activePortalId;
    public bool IsInAlienUniverse => _activePortalId != 0;
    public AlienPhysicsRules ActivePhysics => _activePhysics;
    public BookshelfPortalHub Hub => _hub;

    public AlienPhysicsPortalHubEngine()
    {
        Reset(1337UL, Vector3.Zero);
    }

    public void Reset(ulong worldSeed, Vector3 hubCenter)
    {
        _worldSeed = worldSeed == 0 ? 1337UL : worldSeed;
        _prng = new DeterministicPrng(_worldSeed ^ 0xA11E9007UL);
        _nextPortalId = 1;
        _nextInviteId = 1;
        _friendCount = 0;
        _activePortalId = 0;
        _activePhysics = AlienPhysicsRules.HomeStandard;
        _totalTraversals = 0;
        _lastWildSpawnTick = 0;

        Array.Clear(_portals, 0, _portals.Length);
        Array.Clear(_invites, 0, _invites.Length);
        Array.Clear(_friendIds, 0, _friendIds.Length);

        _hub = new BookshelfPortalHub
        {
            HubCenter = hubCenter,
            ShelfTierCount = ShelfTiers,
            ColumnsPerTier = ShelfColumns,
            TotalSlots = MaxPortals,
            OccupiedSlotCount = 0,
            SelectedSlotIndex = 0
        };

        // Construct the Interstellar-bookshelf 4x16 tesseract lattice around hubCenter
        for (int tier = 0; tier < ShelfTiers; tier++)
        {
            for (int col = 0; col < ShelfColumns; col++)
            {
                int slot = tier * ShelfColumns + col;
                float angle = (col / (float)ShelfColumns) * MathF.Tau;
                float radius = 4.2f;
                float yOffset = 1.2f + tier * 1.45f;
                _bookshelfSlots[slot] = new BookshelfHubEntry
                {
                    SlotIndex = slot,
                    PortalId = 0,
                    Tier = (byte)tier,
                    Column = (byte)col,
                    LocalOffset = new Vector3(MathF.Cos(angle) * radius, yOffset, MathF.Sin(angle) * radius),
                    SpineColorR = 0.25f,
                    SpineColorG = 0.25f,
                    SpineColorB = 0.35f,
                    IsOccupied = false
                };
            }
        }

        // Seed canonical Midnight-Gospel-style wild portals at startup
        ulong gospelSeed = _prng.NextUInt64();
        CreatePortalInternal(
            PortalOriginKind.ProceduralWild,
            PortalVisibilityScope.PublicServer,
            authorEntityId: 0UL,
            title: new FixedString64("Midnight Gospel: Elastic Spire"),
            rules: AlienPhysicsRules.MidnightGospelBouncingBall(gospelSeed),
            worldPos: hubCenter + new Vector3(14.0f, 0.5f, 8.0f),
            microTick: 0UL,
            publishImmediately: true,
            serverSlug: new FixedString64("pub-midnight-bounce"),
            out _);

        SpawnRandomWildPortal(0UL, hubCenter + new Vector3(-16.0f, 0.5f, 12.0f), out _);
        SpawnRandomWildPortal(0UL, hubCenter + new Vector3(10.0f, 0.5f, -18.0f), out _);
    }

    public bool AddFriend(ulong friendEntityId)
    {
        if (friendEntityId == 0UL) return false;
        if (IsFriend(friendEntityId)) return true;
        if (_friendCount >= MaxFriends) return false;
        _friendIds[_friendCount++] = friendEntityId;
        return true;
    }

    public bool IsFriend(ulong entityId)
    {
        for (int i = 0; i < _friendCount; i++)
        {
            if (_friendIds[i] == entityId) return true;
        }
        return false;
    }

    public bool SpawnRandomWildPortal(ulong microTick, Vector3 nearPosition, out uint portalId)
    {
        ulong biomeSeed = _prng.NextUInt64();
        float angle = _prng.NextFloat01() * MathF.Tau;
        float dist = 10.0f + _prng.NextFloat01() * 38.0f;
        Vector3 worldPos = nearPosition + new Vector3(MathF.Cos(angle) * dist, 0.0f, MathF.Sin(angle) * dist);

        int archetype = _prng.Next(4);
        AlienPhysicsRules rules;
        FixedString64 title;
        switch (archetype)
        {
            case 0:
                rules = AlienPhysicsRules.MidnightGospelBouncingBall(biomeSeed);
                title = new FixedString64("Inversion Bounce Sphere");
                break;
            case 1:
                rules = new AlienPhysicsRules
                {
                    GravityMetersPerSec2 = 1.62f,
                    Restitution01 = 0.72f,
                    AirDragPerSec = 0.02f,
                    FrictionCoeff = 0.06f,
                    TimeScale = 0.85f,
                    SwirlAccelMps2 = 0.4f,
                    BodyForm = AlienBodyForm.ElasticGelCube,
                    LawFlags = AlienPhysicsLawFlags.ElasticBounce | AlienPhysicsLawFlags.LowFrictionSlide,
                    BiomeSeed = biomeSeed,
                    PrimaryHueR = 0.28f,
                    PrimaryHueG = 0.94f,
                    PrimaryHueB = 0.68f
                };
                title = new FixedString64("Lunar Gel-Cube Expanse");
                break;
            case 2:
                rules = new AlienPhysicsRules
                {
                    GravityMetersPerSec2 = -3.8f,
                    Restitution01 = 0.55f,
                    AirDragPerSec = 0.35f,
                    FrictionCoeff = 0.45f,
                    TimeScale = 1.25f,
                    SwirlAccelMps2 = 2.2f,
                    BodyForm = AlienBodyForm.GlidingManta,
                    LawFlags = AlienPhysicsLawFlags.InvertedGravity | AlienPhysicsLawFlags.RadialSwirl | AlienPhysicsLawFlags.ViscousAirDrag,
                    BiomeSeed = biomeSeed,
                    PrimaryHueR = 0.34f,
                    PrimaryHueG = 0.62f,
                    PrimaryHueB = 0.98f
                };
                title = new FixedString64("Updraft Manta Tesseract");
                break;
            default:
                rules = new AlienPhysicsRules
                {
                    GravityMetersPerSec2 = 15.5f,
                    Restitution01 = 0.92f,
                    AirDragPerSec = 0.04f,
                    FrictionCoeff = 0.95f,
                    TimeScale = 1.35f,
                    SwirlAccelMps2 = 0.0f,
                    BodyForm = AlienBodyForm.CrystallineGolem,
                    LawFlags = AlienPhysicsLawFlags.ElasticBounce | AlienPhysicsLawFlags.TimeDilation,
                    BiomeSeed = biomeSeed,
                    PrimaryHueR = 0.98f,
                    PrimaryHueG = 0.72f,
                    PrimaryHueB = 0.22f
                };
                title = new FixedString64("Hyper-G Crystal Crucible");
                break;
        }

        return CreatePortalInternal(
            PortalOriginKind.ProceduralWild,
            PortalVisibilityScope.PublicServer,
            authorEntityId: 0UL,
            title: title,
            rules: rules,
            worldPos: worldPos,
            microTick: microTick,
            publishImmediately: false,
            serverSlug: default,
            out portalId);
    }

    public bool CreateCommunityPortal(
        ulong authorEntityId,
        FixedString64 title,
        in AlienPhysicsRules customRules,
        Vector3 worldPos,
        ulong microTick,
        out uint portalId)
    {
        return CreatePortalInternal(
            PortalOriginKind.CommunityCreated,
            PortalVisibilityScope.PrivateLocal,
            authorEntityId,
            title,
            customRules,
            worldPos,
            microTick,
            publishImmediately: false,
            serverSlug: default,
            out portalId);
    }

    public bool PublishPortal(uint portalId, PortalVisibilityScope scope, FixedString64 serverSlug = default)
    {
        int idx = FindPortalIndex(portalId);
        if (idx < 0) return false;

        ref AlienPhysicsPortal portal = ref _portals[idx];
        portal.Visibility = scope;
        portal.IsPublished = scope != PortalVisibilityScope.PrivateLocal;

        if (!serverSlug.Equals(default))
        {
            portal.ServerSlug = serverSlug;
        }
        else if (portal.ServerSlug.Equals(default))
        {
            portal.ServerSlug = scope == PortalVisibilityScope.PublicServer
                ? new FixedString64($"srv-portal-{portal.PortalId:D4}")
                : new FixedString64($"friends-portal-{portal.PortalId:D4}");
        }

        return true;
    }

    public bool SendFriendInvite(uint portalId, ulong fromPlayerId, ulong toPlayerId, ulong microTick, out uint inviteId)
    {
        inviteId = 0;
        if (FindPortalIndex(portalId) < 0 || toPlayerId == 0UL) return false;

        for (int i = 0; i < MaxInvites; i++)
        {
            if (!_invites[i].IsActive)
            {
                inviteId = _nextInviteId++;
                _invites[i] = new PortalFriendInvite
                {
                    InviteId = inviteId,
                    PortalId = portalId,
                    FromPlayerId = fromPlayerId,
                    ToPlayerId = toPlayerId,
                    CreatedTick = microTick,
                    ExpiresAtTick = microTick + InviteLifetimeTicks,
                    Accepted = false,
                    IsActive = true
                };
                return true;
            }
        }
        return false;
    }

    public bool AcceptFriendInvite(uint inviteId, ulong playerId)
    {
        for (int i = 0; i < MaxInvites; i++)
        {
            ref PortalFriendInvite inv = ref _invites[i];
            if (!inv.IsActive || inv.InviteId != inviteId) continue;
            if (inv.ToPlayerId != playerId) return false;

            inv.Accepted = true;
            AddFriend(inv.FromPlayerId);
            AddFriend(playerId);
            return true;
        }
        return false;
    }

    public bool CanTraversePortal(uint portalId, ulong travelerId, bool isBondedNpc)
    {
        int idx = FindPortalIndex(portalId);
        if (idx < 0) return false;
        ref readonly AlienPhysicsPortal portal = ref _portals[idx];

        if (portal.Visibility == PortalVisibilityScope.PublicServer) return true;
        if (portal.AuthorEntityId == travelerId) return true;
        if (portal.Visibility == PortalVisibilityScope.FriendsOnly && (isBondedNpc || IsFriend(travelerId)))
        {
            return true;
        }

        for (int i = 0; i < MaxInvites; i++)
        {
            if (_invites[i].IsActive &&
                _invites[i].PortalId == portalId &&
                _invites[i].ToPlayerId == travelerId &&
                _invites[i].Accepted)
            {
                return true;
            }
        }

        return false;
    }

    public bool TryTraversePortal(uint portalId, ulong travelerId, bool isBondedNpc, ulong microTick, out AlienPhysicsRules activeRules)
    {
        int idx = FindPortalIndex(portalId);
        if (idx < 0 || !CanTraversePortal(portalId, travelerId, isBondedNpc))
        {
            activeRules = _activePhysics;
            return false;
        }

        ref AlienPhysicsPortal portal = ref _portals[idx];
        portal.VisitCount++;
        _activePortalId = portal.PortalId;
        _activePhysics = portal.Physics;
        _totalTraversals++;

        if (portal.BookshelfSlotIndex >= 0 && portal.BookshelfSlotIndex < MaxPortals)
        {
            _hub.SelectedSlotIndex = portal.BookshelfSlotIndex;
        }

        _ = microTick;
        activeRules = _activePhysics;
        return true;
    }

    public void ReturnToHomeUniverse()
    {
        _activePortalId = 0;
        _activePhysics = AlienPhysicsRules.HomeStandard;
    }

    /// <summary>
    /// Deterministic 60Hz kinematics step when the player is inside an <see cref="AlienPhysicsPortal"/>.
    /// Applies altered gravity (e.g., inverted -9.81 m/s^2), elastic ball bounce, drag, and swirl.
    /// </summary>
    public void StepAlienKinematics(ref Vector3 position, ref Vector3 velocity, ref bool isGrounded, float floorY, float ceilingY, float dt)
    {
        if (!IsInAlienUniverse || dt <= 0.0f) return;

        float scaledDt = dt * Math.Clamp(_activePhysics.TimeScale, 0.25f, 2.0f);

        // Apply altered gravity (positive GravityMetersPerSec2 pulls -Y; negative inverted gravity pulls +Y!)
        velocity.Y -= _activePhysics.GravityMetersPerSec2 * scaledDt;

        if ((_activePhysics.LawFlags & AlienPhysicsLawFlags.RadialSwirl) != 0 && _activePhysics.SwirlAccelMps2 != 0.0f)
        {
            Vector3 radial = new(position.X - _hub.HubCenter.X, 0.0f, position.Z - _hub.HubCenter.Z);
            float len = radial.Length();
            if (len > 0.25f)
            {
                Vector3 tangent = new(-radial.Z / len, 0.0f, radial.X / len);
                velocity += tangent * (_activePhysics.SwirlAccelMps2 * scaledDt);
            }
        }

        float damping = MathF.Exp(-Math.Clamp(_activePhysics.AirDragPerSec, 0.0f, 5.0f) * scaledDt);
        velocity *= damping;

        position += velocity * scaledDt;

        float restitution = Math.Clamp(_activePhysics.Restitution01, 0.0f, 0.98f);
        isGrounded = false;

        if (position.Y <= floorY)
        {
            position.Y = floorY;
            if (velocity.Y < 0.0f)
            {
                if (restitution > 0.05f && MathF.Abs(velocity.Y) > 0.6f)
                {
                    velocity.Y = -velocity.Y * restitution;
                }
                else
                {
                    velocity.Y = 0.0f;
                    isGrounded = true;
                }
            }
        }
        else if (position.Y >= ceilingY)
        {
            position.Y = ceilingY;
            if (velocity.Y > 0.0f)
            {
                if (restitution > 0.05f && MathF.Abs(velocity.Y) > 0.6f)
                {
                    velocity.Y = -velocity.Y * restitution;
                }
                else
                {
                    velocity.Y = 0.0f;
                }
            }
        }
    }

    public void StepMicroTick(ulong microTick, Vector3 heroPos)
    {
        // Expire stale invitations without allocating
        for (int i = 0; i < MaxInvites; i++)
        {
            if (_invites[i].IsActive && microTick >= _invites[i].ExpiresAtTick)
            {
                _invites[i].IsActive = false;
            }
        }

        // Periodically spawn a wild Midnight-Gospel portal if capacity permits
        if (microTick > _lastWildSpawnTick && (microTick - _lastWildSpawnTick) >= WildSpawnIntervalTicks)
        {
            _lastWildSpawnTick = microTick;
            int activeCount = CountActivePortals();
            if (activeCount < 16)
            {
                SpawnRandomWildPortal(microTick, heroPos, out _);
            }
        }
    }

    public bool TryGetPortal(uint portalId, out AlienPhysicsPortal portal)
    {
        int idx = FindPortalIndex(portalId);
        if (idx >= 0)
        {
            portal = _portals[idx];
            return true;
        }
        portal = default;
        return false;
    }

    public int CopyActivePortals(Span<AlienPhysicsPortal> dest)
    {
        int written = 0;
        for (int i = 0; i < MaxPortals && written < dest.Length; i++)
        {
            if (_portals[i].IsActive)
            {
                dest[written++] = _portals[i];
            }
        }
        return written;
    }

    public int CopyBookshelfSlots(Span<BookshelfHubEntry> dest)
    {
        int count = Math.Min(MaxPortals, dest.Length);
        _bookshelfSlots.AsSpan(0, count).CopyTo(dest);
        return count;
    }

    public void CopySnapshotTo(ref AlienPhysicsPortalHubSnapshot dest, ulong microTick)
    {
        int active = 0;
        int wild = 0;
        int community = 0;
        int published = 0;
        for (int i = 0; i < MaxPortals; i++)
        {
            if (!_portals[i].IsActive) continue;
            active++;
            if (_portals[i].Kind == PortalOriginKind.ProceduralWild) wild++;
            else if (_portals[i].Kind == PortalOriginKind.CommunityCreated) community++;
            if (_portals[i].IsPublished) published++;
        }

        int pendingInvites = 0;
        for (int i = 0; i < MaxInvites; i++)
        {
            if (_invites[i].IsActive && !_invites[i].Accepted) pendingInvites++;
        }

        dest = new AlienPhysicsPortalHubSnapshot
        {
            Hub = _hub,
            ActivePortalId = _activePortalId,
            ActivePhysics = _activePhysics,
            ActivePortalCount = active,
            WildPortalCount = wild,
            CommunityPortalCount = community,
            PublishedPortalCount = published,
            PendingInviteCount = pendingInvites,
            TotalTraversals = _totalTraversals,
            IsInAlienUniverse = IsInAlienUniverse,
            MicroTick = microTick
        };
    }

    private bool CreatePortalInternal(
        PortalOriginKind kind,
        PortalVisibilityScope visibility,
        ulong authorEntityId,
        FixedString64 title,
        in AlienPhysicsRules rules,
        Vector3 worldPos,
        ulong microTick,
        bool publishImmediately,
        FixedString64 serverSlug,
        out uint portalId)
    {
        int freePortalIdx = -1;
        for (int i = 0; i < MaxPortals; i++)
        {
            if (!_portals[i].IsActive)
            {
                freePortalIdx = i;
                break;
            }
        }

        if (freePortalIdx < 0)
        {
            portalId = 0;
            return false;
        }

        int freeSlot = -1;
        for (int s = 0; s < MaxPortals; s++)
        {
            if (!_bookshelfSlots[s].IsOccupied)
            {
                freeSlot = s;
                break;
            }
        }

        portalId = _nextPortalId++;
        byte tier = freeSlot >= 0 ? (byte)(freeSlot / ShelfColumns) : (byte)0;
        byte col = freeSlot >= 0 ? (byte)(freeSlot % ShelfColumns) : (byte)0;

        _portals[freePortalIdx] = new AlienPhysicsPortal
        {
            PortalId = portalId,
            Kind = kind,
            Visibility = visibility,
            AuthorEntityId = authorEntityId,
            WorldPosition = worldPos,
            BookshelfSlotIndex = freeSlot,
            BookshelfTier = tier,
            BookshelfColumn = col,
            Physics = rules,
            VisitCount = 0,
            SpawnTick = microTick,
            IsPublished = publishImmediately && visibility != PortalVisibilityScope.PrivateLocal,
            IsActive = true,
            Title = title,
            ServerSlug = serverSlug
        };

        if (freeSlot >= 0)
        {
            _bookshelfSlots[freeSlot].PortalId = portalId;
            _bookshelfSlots[freeSlot].SpineColorR = rules.PrimaryHueR;
            _bookshelfSlots[freeSlot].SpineColorG = rules.PrimaryHueG;
            _bookshelfSlots[freeSlot].SpineColorB = rules.PrimaryHueB;
            _bookshelfSlots[freeSlot].IsOccupied = true;
            _hub.OccupiedSlotCount++;
        }

        return true;
    }

    private int FindPortalIndex(uint portalId)
    {
        if (portalId == 0) return -1;
        for (int i = 0; i < MaxPortals; i++)
        {
            if (_portals[i].IsActive && _portals[i].PortalId == portalId)
            {
                return i;
            }
        }
        return -1;
    }

    private int CountActivePortals()
    {
        int count = 0;
        for (int i = 0; i < MaxPortals; i++)
        {
            if (_portals[i].IsActive) count++;
        }
        return count;
    }
}
