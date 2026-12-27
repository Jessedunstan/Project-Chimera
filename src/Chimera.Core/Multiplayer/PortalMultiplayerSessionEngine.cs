using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Chimera.Core.Common;
using Chimera.Core.Portals;

namespace Chimera.Core.Multiplayer;

/// <summary>
/// Active network role of the local <see cref="PortalMultiplayerSessionEngine"/>.
/// </summary>
public enum MultiplayerSessionRole : byte
{
    Offline = 0,
    Host = 1,
    Client = 2
}

/// <summary>
/// Deterministic authorization outcome when evaluating portal multiplayer join requests.
/// </summary>
public enum PortalAccessResult : byte
{
    Allowed = 0,
    DeniedNotFriend = 1,
    DeniedPortalNotPublished = 2,
    DeniedFull = 3,
    DeniedSeedMismatch = 4
}

/// <summary>
/// Bitmask flags packed into <see cref="RemotePlayerState.Flags"/>.
/// </summary>
[Flags]
public enum RemotePlayerFlags : byte
{
    None = 0,
    Grounded = 1 << 0,
    Mining = 1 << 1,
    Gliding = 1 << 2
}

/// <summary>
/// Unmanaged 32-byte UTF-8 fixed-capacity string buffer for zero-GC multiplayer records.
/// </summary>
[StructLayout(LayoutKind.Sequential, Size = 32)]
public unsafe struct FixedString32 : IEquatable<FixedString32>
{
    public const int MaxCapacity = 31;

    private fixed byte _buffer[31];
    private byte _length;

    public readonly int Length => _length;
    public readonly bool IsEmpty => _length == 0;

    public FixedString32(ReadOnlySpan<char> text)
    {
        _length = 0;
        if (text.IsEmpty)
        {
            return;
        }

        if (text.Length > MaxCapacity)
        {
            text = text[..MaxCapacity];
        }

        fixed (byte* ptr = _buffer)
        {
            var span = new Span<byte>(ptr, MaxCapacity);
            while (!text.IsEmpty)
            {
                if (Encoding.UTF8.TryGetBytes(text, span, out int bytesWritten))
                {
                    _length = (byte)bytesWritten;
                    return;
                }
                text = text[..^1];
            }
        }
    }

    public FixedString32(string? text) : this(text.AsSpan()) { }

    public readonly ReadOnlySpan<byte> AsSpan()
    {
        fixed (byte* ptr = _buffer)
        {
            return new ReadOnlySpan<byte>(ptr, _length);
        }
    }

    public readonly int CopyTo(Span<char> destination)
    {
        if (_length == 0 || destination.IsEmpty)
        {
            return 0;
        }

        fixed (byte* ptr = _buffer)
        {
            return Encoding.UTF8.GetChars(new ReadOnlySpan<byte>(ptr, _length), destination);
        }
    }

    public override readonly string ToString()
    {
        if (_length == 0)
        {
            return string.Empty;
        }

        fixed (byte* ptr = _buffer)
        {
            return Encoding.UTF8.GetString(ptr, _length);
        }
    }

    public readonly bool Equals(FixedString32 other)
    {
        if (_length != other._length)
        {
            return false;
        }

        fixed (byte* a = _buffer)
        {
            byte* b = other._buffer;
            return new ReadOnlySpan<byte>(a, _length).SequenceEqual(new ReadOnlySpan<byte>(b, _length));
        }
    }

    public override readonly bool Equals(object? obj) => obj is FixedString32 other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        fixed (byte* ptr = _buffer)
        {
            for (int i = 0; i < _length; i++)
            {
                hash.Add(ptr[i]);
            }
        }
        return hash.ToHashCode();
    }

    public static bool operator ==(FixedString32 left, FixedString32 right) => left.Equals(right);
    public static bool operator !=(FixedString32 left, FixedString32 right) => !left.Equals(right);
    public static implicit operator FixedString32(string text) => new(text);
}

/// <summary>
/// Unmanaged friend roster entry for portal authorization and peer endpoint discovery.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct FriendRecord
{
    public ulong FriendId;
    public ulong FriendCodeHash;
    public ulong LinkedPortalId;
    public uint EndpointIpv4;
    public ushort Port;
    public bool IsAccepted;
    public bool IsOnline;
    public FixedString32 DisplayName;
}

/// <summary>
/// Unmanaged descriptor of an active hosted or joined portal multiplayer session.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct HostedPortalSession
{
    public ulong PortalId;
    public ulong HostFriendId;
    public ulong WorldSeedHash;
    public int MaxPlayers;
    public int ConnectedCount;
    public ushort Port;
    public PortalVisibilityScope Visibility;
    public bool IsActive;
}

/// <summary>
/// Unmanaged replicated kinetic and tool state for a remote multiplayer peer.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct RemotePlayerState
{
    public ulong FriendId;
    public ulong LastTick;
    public Vector3 Position;
    public Vector3 Velocity;
    public int PeerId;
    public float Yaw;
    public float Pitch;
    public ushort HeldMaterialId;
    public byte Flags;
    public bool IsConnected;
}

/// <summary>
/// Unmanaged voxel excavation or placement operation replicated across portal peers.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RemoteVoxelEditOp
{
    public int PeerId;
    public int VoxelX;
    public int VoxelY;
    public int VoxelZ;
    public uint Sequence;
    public ushort MaterialId;
    public bool IsCarve;
    private byte _pad0;
}

/// <summary>
/// Unmanaged lock-free telemetry snapshot of <see cref="PortalMultiplayerSessionEngine"/> state.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PortalMultiplayerSessionSnapshot
{
    public MultiplayerSessionRole Role;
    private byte _pad0;
    private ushort _pad1;
    private uint _pad2;
    public HostedPortalSession Session;
    public ulong LocalFriendId;
    public ulong CurrentMicroTick;
    public int FriendCount;
    public int AcceptedFriendCount;
    public int RemotePlayerCount;
    public int PendingVoxelEditCount;
    public ulong DroppedVoxelEditCount;
}

/// <summary>
/// Pure C# 0-GC deterministic multiplayer session engine for portal hosting, friend authorization,
/// remote player heartbeat replication, and bounded voxel edit op buffering.
/// Zero Godot references; <see cref="System.Numerics"/> only.
/// </summary>
public sealed class PortalMultiplayerSessionEngine
{
    public const int MaxFriends = 64;
    public const int MaxRemotePlayers = 32;
    public const int MaxRemoteVoxelEditQueue = 512; // Must remain power of two
    public const ulong DefaultPeerHeartbeatTimeoutTicks = SimulationConstants.MicroTicksPerSecond * 10UL;

    private const ulong FriendIdDomainSalt = 0x465249454E444944UL;
    private const ulong FriendCodeDomainSalt = 0x4348494D46524E44UL;
    private const int RingIndexMask = MaxRemoteVoxelEditQueue - 1;

    private readonly ContiguousBuffer<FriendRecord> _friends = new(MaxFriends);
    private readonly ContiguousBuffer<RemotePlayerState> _remotePlayers = new(MaxRemotePlayers);
    private readonly RemoteVoxelEditOp[] _voxelEditRing = new RemoteVoxelEditOp[MaxRemoteVoxelEditQueue];

    private MultiplayerSessionRole _role = MultiplayerSessionRole.Offline;
    private HostedPortalSession _session;
    private ulong _localFriendId;
    private ulong _currentMicroTick;
    private ulong _peerTimeoutTicks = DefaultPeerHeartbeatTimeoutTicks;
    private ulong _droppedVoxelEditCount;
    private int _editHead;
    private int _editTail;
    private int _editCount;

    public MultiplayerSessionRole Role => _role;
    public HostedPortalSession CurrentSession => _session;
    public ulong LocalFriendId => _localFriendId;
    public ulong CurrentMicroTick => _currentMicroTick;
    public int PendingVoxelEditCount => _editCount;
    public ulong DroppedVoxelEditCount => _droppedVoxelEditCount;

    public ulong PeerTimeoutTicks
    {
        get => _peerTimeoutTicks;
        set => _peerTimeoutTicks = value == 0UL ? 1UL : value;
    }

    public ReadOnlySpan<FriendRecord> Friends => _friends.AsReadOnlySpan();
    public ReadOnlySpan<RemotePlayerState> RemotePlayers => _remotePlayers.AsReadOnlySpan();

    /// <summary>
    /// Begins hosting a portal multiplayer session for the given world seed and visibility scope.
    /// </summary>
    public bool StartHosting(
        ulong hostFriendId,
        ulong portalId,
        ushort port,
        ulong worldSeedHash,
        PortalVisibilityScope visibility,
        int maxPlayers)
    {
        if (portalId == 0UL || maxPlayers <= 0)
        {
            return false;
        }

        _remotePlayers.Clear();
        ClearVoxelEditQueue();

        _role = MultiplayerSessionRole.Host;
        _localFriendId = hostFriendId;
        _session = new HostedPortalSession
        {
            PortalId = portalId,
            HostFriendId = hostFriendId,
            WorldSeedHash = worldSeedHash,
            MaxPlayers = Math.Min(maxPlayers, MaxRemotePlayers + 1),
            ConnectedCount = 1,
            Port = port,
            Visibility = visibility,
            IsActive = true
        };

        return true;
    }

    /// <summary>
    /// Terminates the active host or client portal session and clears transient peer/edit buffers.
    /// Preserves the persistent friend roster.
    /// </summary>
    public void StopSession()
    {
        _role = MultiplayerSessionRole.Offline;
        _session = default;
        _remotePlayers.Clear();
        ClearVoxelEditQueue();
    }

    /// <summary>
    /// Attempts to initiate a client-side join into a remote portal session.
    /// Validates friend status when the target portal is linked to a known friend record.
    /// </summary>
    public bool TryBeginJoin(
        ulong localFriendId,
        ulong portalId,
        ulong expectedWorldSeedHash,
        out PortalAccessResult result)
    {
        if (portalId == 0UL || localFriendId == 0UL)
        {
            result = PortalAccessResult.DeniedPortalNotPublished;
            return false;
        }

        if (_role == MultiplayerSessionRole.Host && _session.IsActive)
        {
            if (_session.PortalId != portalId)
            {
                result = PortalAccessResult.DeniedPortalNotPublished;
                return false;
            }

            if (_session.WorldSeedHash != expectedWorldSeedHash)
            {
                result = PortalAccessResult.DeniedSeedMismatch;
                return false;
            }

            result = PortalAccessResult.DeniedNotFriend;
            return false;
        }

        ulong hostFriendId = 0UL;
        ushort hostPort = 0;
        PortalVisibilityScope inferredVisibility = PortalVisibilityScope.PublicServer;

        ReadOnlySpan<FriendRecord> friends = _friends.AsReadOnlySpan();
        for (int i = 0; i < friends.Length; i++)
        {
            if (friends[i].LinkedPortalId != portalId)
            {
                continue;
            }

            if (!friends[i].IsAccepted)
            {
                result = PortalAccessResult.DeniedNotFriend;
                return false;
            }

            if (!friends[i].IsOnline)
            {
                result = PortalAccessResult.DeniedPortalNotPublished;
                return false;
            }

            hostFriendId = friends[i].FriendId;
            hostPort = friends[i].Port;
            inferredVisibility = PortalVisibilityScope.FriendsOnly;
            break;
        }

        _remotePlayers.Clear();
        ClearVoxelEditQueue();

        _role = MultiplayerSessionRole.Client;
        _localFriendId = localFriendId;
        _session = new HostedPortalSession
        {
            PortalId = portalId,
            HostFriendId = hostFriendId,
            WorldSeedHash = expectedWorldSeedHash,
            MaxPlayers = MaxRemotePlayers + 1,
            ConnectedCount = 1,
            Port = hostPort,
            Visibility = inferredVisibility,
            IsActive = true
        };

        result = PortalAccessResult.Allowed;
        return true;
    }

    /// <summary>
    /// Attempts to initiate a client-side join against an explicitly discovered <see cref="HostedPortalSession"/>,
    /// validating publication state, capacity, friend access, and world seed hash parity.
    /// </summary>
    public bool TryBeginJoin(
        ulong localFriendId,
        in HostedPortalSession targetSession,
        ulong expectedWorldSeedHash,
        out PortalAccessResult result)
    {
        if (!targetSession.IsActive ||
            targetSession.PortalId == 0UL ||
            targetSession.Visibility == PortalVisibilityScope.PrivateLocal)
        {
            result = PortalAccessResult.DeniedPortalNotPublished;
            return false;
        }

        if (targetSession.WorldSeedHash != expectedWorldSeedHash)
        {
            result = PortalAccessResult.DeniedSeedMismatch;
            return false;
        }

        if (targetSession.Visibility == PortalVisibilityScope.FriendsOnly &&
            localFriendId != targetSession.HostFriendId &&
            !IsAcceptedFriend(targetSession.HostFriendId))
        {
            result = PortalAccessResult.DeniedNotFriend;
            return false;
        }

        if (targetSession.MaxPlayers <= 0 || targetSession.ConnectedCount >= targetSession.MaxPlayers)
        {
            result = PortalAccessResult.DeniedFull;
            return false;
        }

        _remotePlayers.Clear();
        ClearVoxelEditQueue();

        _role = MultiplayerSessionRole.Client;
        _localFriendId = localFriendId;
        _session = targetSession;
        _session.ConnectedCount = Math.Min(targetSession.MaxPlayers, targetSession.ConnectedCount + 1);

        result = PortalAccessResult.Allowed;
        return true;
    }

    /// <summary>
    /// Adds a friend entry to the fixed-capacity roster using a friend code and IPv4 endpoint.
    /// New entries start unaccepted until <see cref="TryAcceptFriend"/> is called.
    /// </summary>
    public bool TryAddFriend(
        string displayName,
        string friendCode,
        string endpointIp,
        ushort port,
        out ulong friendId)
    {
        friendId = 0UL;
        if (string.IsNullOrWhiteSpace(friendCode) || _friends.Count >= MaxFriends)
        {
            return false;
        }

        if (!TryParseIpv4(endpointIp.AsSpan(), out uint endpointIpv4))
        {
            return false;
        }

        ulong codeHash = HashFriendCode(friendCode.AsSpan());
        ulong derivedFriendId = Mix64(codeHash ^ FriendIdDomainSalt);
        if (derivedFriendId == 0UL)
        {
            derivedFriendId = 1UL;
        }

        ReadOnlySpan<FriendRecord> existing = _friends.AsReadOnlySpan();
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i].FriendCodeHash == codeHash || existing[i].FriendId == derivedFriendId)
            {
                friendId = existing[i].FriendId;
                return false;
            }
        }

        friendId = derivedFriendId;
        _friends.Add(new FriendRecord
        {
            FriendId = derivedFriendId,
            FriendCodeHash = codeHash,
            LinkedPortalId = 0UL,
            EndpointIpv4 = endpointIpv4,
            Port = port,
            IsAccepted = false,
            IsOnline = false,
            DisplayName = new FixedString32(displayName)
        });

        return true;
    }

    /// <summary>
    /// Marks a pending friend roster entry as accepted.
    /// </summary>
    public bool TryAcceptFriend(ulong friendId)
    {
        if (friendId == 0UL)
        {
            return false;
        }

        Span<FriendRecord> friends = _friends.AsSpan();
        for (int i = 0; i < friends.Length; i++)
        {
            if (friends[i].FriendId == friendId)
            {
                friends[i].IsAccepted = true;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Removes a friend entry from the roster while preserving remaining order.
    /// </summary>
    public bool TryRemoveFriend(ulong friendId)
    {
        if (friendId == 0UL)
        {
            return false;
        }

        Span<FriendRecord> friends = _friends.AsSpan();
        for (int i = 0; i < friends.Length; i++)
        {
            if (friends[i].FriendId == friendId)
            {
                for (int j = i + 1; j < friends.Length; j++)
                {
                    friends[j - 1] = friends[j];
                }
                friends[^1] = default;
                _friends.Count--;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Updates online status and linked portal ID for an existing friend without heap allocation.
    /// </summary>
    public bool TryUpdateFriendPresence(ulong friendId, bool isOnline, ulong linkedPortalId)
    {
        if (friendId == 0UL)
        {
            return false;
        }

        Span<FriendRecord> friends = _friends.AsSpan();
        for (int i = 0; i < friends.Length; i++)
        {
            if (friends[i].FriendId == friendId)
            {
                friends[i].IsOnline = isOnline;
                friends[i].LinkedPortalId = linkedPortalId;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Authorizes an incoming peer join request against the currently hosted portal session.
    /// Zero allocations on the hot authorization path.
    /// </summary>
    public bool TryAuthorizePeerJoin(ulong peerFriendId, ulong portalId, out PortalAccessResult result)
    {
        if (_role != MultiplayerSessionRole.Host ||
            !_session.IsActive ||
            _session.PortalId != portalId ||
            _session.Visibility == PortalVisibilityScope.PrivateLocal)
        {
            result = PortalAccessResult.DeniedPortalNotPublished;
            return false;
        }

        if (peerFriendId == 0UL)
        {
            result = PortalAccessResult.DeniedNotFriend;
            return false;
        }

        if (_session.Visibility == PortalVisibilityScope.FriendsOnly &&
            peerFriendId != _session.HostFriendId &&
            !IsAcceptedFriend(peerFriendId))
        {
            result = PortalAccessResult.DeniedNotFriend;
            return false;
        }

        if (!IsFriendConnectedAsRemotePeer(peerFriendId) && _session.ConnectedCount >= _session.MaxPlayers)
        {
            result = PortalAccessResult.DeniedFull;
            return false;
        }

        result = PortalAccessResult.Allowed;
        return true;
    }

    /// <summary>
    /// Host-side authorization overload that also validates the peer's reported world seed hash.
    /// </summary>
    public bool TryAuthorizePeerJoin(
        ulong peerFriendId,
        ulong portalId,
        ulong peerWorldSeedHash,
        out PortalAccessResult result)
    {
        if (_session.IsActive && _session.PortalId == portalId && _session.WorldSeedHash != peerWorldSeedHash)
        {
            result = PortalAccessResult.DeniedSeedMismatch;
            return false;
        }

        return TryAuthorizePeerJoin(peerFriendId, portalId, out result);
    }

    /// <summary>
    /// Inserts or updates a remote player's kinetic state in 0B GC contiguous storage.
    /// </summary>
    public bool UpsertRemotePlayer(in RemotePlayerState state)
    {
        Span<RemotePlayerState> players = _remotePlayers.AsSpan();
        int firstDisconnectedIndex = -1;

        for (int i = 0; i < players.Length; i++)
        {
            if (players[i].PeerId == state.PeerId)
            {
                players[i] = state;
                RecalculateConnectedCount();
                return true;
            }

            if (!players[i].IsConnected && firstDisconnectedIndex < 0)
            {
                firstDisconnectedIndex = i;
            }
        }

        if (_remotePlayers.Count < MaxRemotePlayers)
        {
            _remotePlayers.Add(state);
            RecalculateConnectedCount();
            return true;
        }

        if (firstDisconnectedIndex >= 0)
        {
            players[firstDisconnectedIndex] = state;
            RecalculateConnectedCount();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Removes a remote player by peer ID and updates <see cref="HostedPortalSession.ConnectedCount"/>.
    /// </summary>
    public bool RemoveRemotePlayer(int peerId)
    {
        Span<RemotePlayerState> players = _remotePlayers.AsSpan();
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i].PeerId == peerId)
            {
                int lastIndex = players.Length - 1;
                if (i != lastIndex)
                {
                    players[i] = players[lastIndex];
                }
                players[lastIndex] = default;
                _remotePlayers.Count--;
                RecalculateConnectedCount();
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Enqueues a remote voxel excavation or placement operation into the bounded 0-GC ring buffer.
    /// </summary>
    public bool EnqueueRemoteVoxelEdit(in RemoteVoxelEditOp op)
    {
        if (_editCount >= MaxRemoteVoxelEditQueue)
        {
            _droppedVoxelEditCount++;
            return false;
        }

        _voxelEditRing[_editTail] = op;
        _editTail = (_editTail + 1) & RingIndexMask;
        _editCount++;
        return true;
    }

    /// <summary>
    /// Dequeues the next pending remote voxel edit operation with 0B heap allocation.
    /// </summary>
    public bool TryDequeueRemoteVoxelEdit(out RemoteVoxelEditOp op)
    {
        if (_editCount == 0)
        {
            op = default;
            return false;
        }

        op = _voxelEditRing[_editHead];
        _voxelEditRing[_editHead] = default;
        _editHead = (_editHead + 1) & RingIndexMask;
        _editCount--;
        return true;
    }

    /// <summary>
    /// Advances the deterministic 60Hz session heartbeat watchdog, aging out stale remote peers
    /// and updating <see cref="HostedPortalSession.ConnectedCount"/> with 0B steady-state GC allocation.
    /// </summary>
    public void Tick(ulong microTickIndex)
    {
        _currentMicroTick = microTickIndex;

        if (!_session.IsActive || _role == MultiplayerSessionRole.Offline)
        {
            _session.ConnectedCount = 0;
            return;
        }

        Span<RemotePlayerState> players = _remotePlayers.AsSpan();
        int connectedRemoteCount = 0;

        for (int i = 0; i < players.Length; i++)
        {
            ref RemotePlayerState player = ref players[i];
            if (!player.IsConnected)
            {
                continue;
            }

            if (microTickIndex > player.LastTick && (microTickIndex - player.LastTick) > _peerTimeoutTicks)
            {
                player.IsConnected = false;
                continue;
            }

            connectedRemoteCount++;
        }

        _session.ConnectedCount = 1 + connectedRemoteCount;
    }

    /// <summary>
    /// Looks up a friend roster entry by ID without heap allocation.
    /// </summary>
    public bool TryGetFriend(ulong friendId, out FriendRecord record)
    {
        ReadOnlySpan<FriendRecord> friends = _friends.AsReadOnlySpan();
        for (int i = 0; i < friends.Length; i++)
        {
            if (friends[i].FriendId == friendId)
            {
                record = friends[i];
                return true;
            }
        }

        record = default;
        return false;
    }

    /// <summary>
    /// Looks up a remote peer state by peer ID without heap allocation.
    /// </summary>
    public bool TryGetRemotePlayer(int peerId, out RemotePlayerState state)
    {
        ReadOnlySpan<RemotePlayerState> players = _remotePlayers.AsReadOnlySpan();
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i].PeerId == peerId)
            {
                state = players[i];
                return true;
            }
        }

        state = default;
        return false;
    }

    /// <summary>
    /// Produces an unmanaged snapshot of session telemetry for <c>DoubleBufferedSnapshot</c> boundaries.
    /// </summary>
    public PortalMultiplayerSessionSnapshot CaptureSnapshot()
    {
        int acceptedCount = 0;
        ReadOnlySpan<FriendRecord> friends = _friends.AsReadOnlySpan();
        for (int i = 0; i < friends.Length; i++)
        {
            if (friends[i].IsAccepted)
            {
                acceptedCount++;
            }
        }

        return new PortalMultiplayerSessionSnapshot
        {
            Role = _role,
            Session = _session,
            LocalFriendId = _localFriendId,
            CurrentMicroTick = _currentMicroTick,
            FriendCount = _friends.Count,
            AcceptedFriendCount = acceptedCount,
            RemotePlayerCount = _remotePlayers.Count,
            PendingVoxelEditCount = _editCount,
            DroppedVoxelEditCount = _droppedVoxelEditCount
        };
    }

    /// <summary>
    /// Computes a deterministic 64-bit SplitMix64 hash representing a friend pairing token.
    /// Zero heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong ComputeFriendCodeHash(ulong friendId, ulong seedHash)
    {
        ulong h = Mix64(friendId ^ FriendCodeDomainSalt);
        return Mix64(h ^ seedHash);
    }

    /// <summary>
    /// Formats a deterministic human-shareable friend code (<c>CHM-XXXX-XXXX-XXXX</c>) from
    /// <paramref name="friendId"/> and <paramref name="seedHash"/>.
    /// </summary>
    public static string ComputeFriendCode(ulong friendId, ulong seedHash)
    {
        Span<char> buffer = stackalloc char[18];
        TryFormatFriendCode(friendId, seedHash, buffer, out int written);
        return new string(buffer[..written]);
    }

    /// <summary>
    /// Zero-allocation formatter for <see cref="ComputeFriendCode"/> into a caller-supplied char buffer.
    /// Requires at least 18 characters (<c>CHM-XXXX-XXXX-XXXX</c>).
    /// </summary>
    public static bool TryFormatFriendCode(
        ulong friendId,
        ulong seedHash,
        Span<char> destination,
        out int charsWritten)
    {
        const string HexAlphabet = "0123456789ABCDEF";
        const int RequiredLength = 18;

        if (destination.Length < RequiredLength)
        {
            charsWritten = 0;
            return false;
        }

        ulong codeBits = ComputeFriendCodeHash(friendId, seedHash);

        destination[0] = 'C';
        destination[1] = 'H';
        destination[2] = 'M';
        destination[3] = '-';
        WriteHexQuad(destination.Slice(4, 4), (uint)((codeBits >> 48) & 0xFFFFUL), HexAlphabet);
        destination[8] = '-';
        WriteHexQuad(destination.Slice(9, 4), (uint)((codeBits >> 32) & 0xFFFFUL), HexAlphabet);
        destination[13] = '-';
        WriteHexQuad(destination.Slice(14, 4), (uint)((codeBits >> 16) & 0xFFFFUL), HexAlphabet);

        charsWritten = RequiredLength;
        return true;
    }

    /// <summary>
    /// Deterministically hashes a friend code string (trimmed, ASCII-uppercased) into a 64-bit token.
    /// </summary>
    public static ulong HashFriendCode(ReadOnlySpan<char> friendCode)
    {
        ReadOnlySpan<char> trimmed = friendCode.Trim();
        ulong hash = 0xCBF29CE484222325UL;
        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            if (c >= 'a' && c <= 'z')
            {
                c = (char)(c - ('a' - 'A'));
            }

            hash ^= c;
            hash *= 0x100000001B3UL;
        }

        return Mix64(hash ^ FriendCodeDomainSalt);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteHexQuad(Span<char> dest, uint value16, string hexAlphabet)
    {
        dest[0] = hexAlphabet[(int)((value16 >> 12) & 0xFU)];
        dest[1] = hexAlphabet[(int)((value16 >> 8) & 0xFU)];
        dest[2] = hexAlphabet[(int)((value16 >> 4) & 0xFU)];
        dest[3] = hexAlphabet[(int)(value16 & 0xFU)];
    }

    private bool IsAcceptedFriend(ulong friendId)
    {
        if (friendId == 0UL)
        {
            return false;
        }

        ReadOnlySpan<FriendRecord> friends = _friends.AsReadOnlySpan();
        for (int i = 0; i < friends.Length; i++)
        {
            if (friends[i].FriendId == friendId && friends[i].IsAccepted)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsFriendConnectedAsRemotePeer(ulong friendId)
    {
        ReadOnlySpan<RemotePlayerState> players = _remotePlayers.AsReadOnlySpan();
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i].IsConnected && players[i].FriendId == friendId)
            {
                return true;
            }
        }

        return false;
    }

    private void RecalculateConnectedCount()
    {
        if (!_session.IsActive || _role == MultiplayerSessionRole.Offline)
        {
            _session.ConnectedCount = 0;
            return;
        }

        int connectedRemoteCount = 0;
        ReadOnlySpan<RemotePlayerState> players = _remotePlayers.AsReadOnlySpan();
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i].IsConnected)
            {
                connectedRemoteCount++;
            }
        }

        _session.ConnectedCount = 1 + connectedRemoteCount;
    }

    private void ClearVoxelEditQueue()
    {
        Array.Clear(_voxelEditRing, 0, _voxelEditRing.Length);
        _editHead = 0;
        _editTail = 0;
        _editCount = 0;
    }

    private static bool TryParseIpv4(ReadOnlySpan<char> ipText, out uint ipv4)
    {
        ReadOnlySpan<char> trimmed = ipText.Trim();
        if (trimmed.IsEmpty)
        {
            ipv4 = 0u;
            return true;
        }

        if (trimmed.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            ipv4 = 0x7F000001u;
            return true;
        }

        uint packed = 0u;
        int octetIndex = 0;
        int currentOctet = 0;
        int digitCount = 0;

        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            if (c == '.')
            {
                if (digitCount == 0 || octetIndex >= 3 || currentOctet > 255)
                {
                    ipv4 = 0u;
                    return false;
                }

                packed = (packed << 8) | (uint)currentOctet;
                octetIndex++;
                currentOctet = 0;
                digitCount = 0;
            }
            else if (c >= '0' && c <= '9')
            {
                currentOctet = (currentOctet * 10) + (c - '0');
                digitCount++;
                if (digitCount > 3 || currentOctet > 255)
                {
                    ipv4 = 0u;
                    return false;
                }
            }
            else
            {
                ipv4 = 0u;
                return false;
            }
        }

        if (octetIndex != 3 || digitCount == 0 || currentOctet > 255)
        {
            ipv4 = 0u;
            return false;
        }

        ipv4 = (packed << 8) | (uint)currentOctet;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Mix64(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
