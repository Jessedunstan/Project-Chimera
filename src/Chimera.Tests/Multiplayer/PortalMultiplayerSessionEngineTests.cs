using System;
using System.Numerics;
using Chimera.Core.Multiplayer;
using Chimera.Core.Portals;
using Xunit;

namespace Chimera.Tests.Multiplayer;

/// <summary>
/// Independent runtime behavioral acceptance tests (Invariant VI) for <see cref="PortalMultiplayerSessionEngine"/>.
/// Covers friend-list authorization, public server capacity, seed/publication checks,
/// remote player lifecycle, FIFO voxel edit ring ordering, 1,000-tick heartbeat timeouts,
/// finite floating-point guarantees, and 0B steady-state GC allocation.
/// </summary>
public class PortalMultiplayerSessionEngineTests
{
    private const ulong HostFriendId = 10001UL;
    private const ulong PortalId = 0x504F5254414C3031UL;
    private const ushort ServerPort = 27777;
    private const ulong WorldSeedHash = 0x3249654F4F449540UL;

    [Fact]
    public void FriendsOnlyPortal_DeniesUnacceptedAndUnknownPeers_AllowsAfterAcceptFriend()
    {
        var engine = new PortalMultiplayerSessionEngine();

        bool started = engine.StartHosting(
            HostFriendId,
            PortalId,
            ServerPort,
            WorldSeedHash,
            PortalVisibilityScope.FriendsOnly,
            maxPlayers: 4);

        Assert.True(started);
        Assert.Equal(MultiplayerSessionRole.Host, engine.Role);
        Assert.True(engine.CurrentSession.IsActive);
        Assert.Equal(1, engine.CurrentSession.ConnectedCount);

        const ulong unknownPeerId = 999999UL;
        bool unknownAuthorized = engine.TryAuthorizePeerJoin(unknownPeerId, PortalId, WorldSeedHash, out PortalAccessResult unknownResult);
        Assert.False(unknownAuthorized);
        Assert.Equal(PortalAccessResult.DeniedNotFriend, unknownResult);

        bool added = engine.TryAddFriend("Urist", "CHM-1111-2222-3333", "192.168.1.42", 27778, out ulong friendId);
        Assert.True(added);
        Assert.NotEqual(0UL, friendId);

        // Added friend starts unaccepted -> must still be denied on FriendsOnly portal.
        bool unacceptedAuthorized = engine.TryAuthorizePeerJoin(friendId, PortalId, WorldSeedHash, out PortalAccessResult unacceptedResult);
        Assert.False(unacceptedAuthorized);
        Assert.Equal(PortalAccessResult.DeniedNotFriend, unacceptedResult);

        // Accept friend -> now authorized.
        Assert.True(engine.TryAcceptFriend(friendId));
        bool acceptedAuthorized = engine.TryAuthorizePeerJoin(friendId, PortalId, WorldSeedHash, out PortalAccessResult acceptedResult);
        Assert.True(acceptedAuthorized);
        Assert.Equal(PortalAccessResult.Allowed, acceptedResult);
    }

    [Fact]
    public void PublicServerPortal_AllowsNonFriendsUpToMaxPlayers_ThenDeniesFull()
    {
        var engine = new PortalMultiplayerSessionEngine();

        bool started = engine.StartHosting(
            HostFriendId,
            PortalId,
            ServerPort,
            WorldSeedHash,
            PortalVisibilityScope.PublicServer,
            maxPlayers: 3);

        Assert.True(started);
        Assert.Equal(3, engine.CurrentSession.MaxPlayers);
        Assert.Equal(1, engine.CurrentSession.ConnectedCount);

        const ulong stranger1Id = 20001UL;
        const ulong stranger2Id = 20002UL;
        const ulong stranger3Id = 20003UL;

        // Slot 2 of 3 (stranger 1)
        Assert.True(engine.TryAuthorizePeerJoin(stranger1Id, PortalId, WorldSeedHash, out PortalAccessResult auth1));
        Assert.Equal(PortalAccessResult.Allowed, auth1);
        Assert.True(engine.UpsertRemotePlayer(new RemotePlayerState
        {
            FriendId = stranger1Id,
            PeerId = 1,
            LastTick = 1UL,
            Position = new Vector3(10f, 32f, 10f),
            Velocity = Vector3.Zero,
            IsConnected = true
        }));
        Assert.Equal(2, engine.CurrentSession.ConnectedCount);

        // Slot 3 of 3 (stranger 2)
        Assert.True(engine.TryAuthorizePeerJoin(stranger2Id, PortalId, WorldSeedHash, out PortalAccessResult auth2));
        Assert.Equal(PortalAccessResult.Allowed, auth2);
        Assert.True(engine.UpsertRemotePlayer(new RemotePlayerState
        {
            FriendId = stranger2Id,
            PeerId = 2,
            LastTick = 1UL,
            Position = new Vector3(14f, 32f, 10f),
            Velocity = Vector3.Zero,
            IsConnected = true
        }));
        Assert.Equal(3, engine.CurrentSession.ConnectedCount);

        // Session is now at MaxPlayers (3) -> stranger 3 must be denied with DeniedFull.
        bool auth3Ok = engine.TryAuthorizePeerJoin(stranger3Id, PortalId, WorldSeedHash, out PortalAccessResult auth3);
        Assert.False(auth3Ok);
        Assert.Equal(PortalAccessResult.DeniedFull, auth3);
    }

    [Fact]
    public void AuthorizePeerJoin_DeniesSeedMismatch_AndInactiveOrUnpublishedPortals()
    {
        var engine = new PortalMultiplayerSessionEngine();

        // Offline / not started yet -> DeniedPortalNotPublished
        Assert.False(engine.TryAuthorizePeerJoin(20001UL, PortalId, WorldSeedHash, out PortalAccessResult offlineResult));
        Assert.Equal(PortalAccessResult.DeniedPortalNotPublished, offlineResult);

        // PrivateLocal (unpublished) -> DeniedPortalNotPublished
        Assert.True(engine.StartHosting(
            HostFriendId,
            PortalId,
            ServerPort,
            WorldSeedHash,
            PortalVisibilityScope.PrivateLocal,
            maxPlayers: 4));

        Assert.False(engine.TryAuthorizePeerJoin(HostFriendId, PortalId, WorldSeedHash, out PortalAccessResult privateResult));
        Assert.Equal(PortalAccessResult.DeniedPortalNotPublished, privateResult);

        // PublicServer with wrong seed -> DeniedSeedMismatch; wrong portalId -> DeniedPortalNotPublished
        Assert.True(engine.StartHosting(
            HostFriendId,
            PortalId,
            ServerPort,
            WorldSeedHash,
            PortalVisibilityScope.PublicServer,
            maxPlayers: 4));

        const ulong wrongSeedHash = WorldSeedHash ^ 0xFFUL;
        Assert.False(engine.TryAuthorizePeerJoin(20001UL, PortalId, wrongSeedHash, out PortalAccessResult mismatchResult));
        Assert.Equal(PortalAccessResult.DeniedSeedMismatch, mismatchResult);

        Assert.False(engine.TryAuthorizePeerJoin(20001UL, PortalId + 1UL, WorldSeedHash, out PortalAccessResult wrongPortalResult));
        Assert.Equal(PortalAccessResult.DeniedPortalNotPublished, wrongPortalResult);

        // StopSession -> inactive portal -> DeniedPortalNotPublished
        engine.StopSession();
        Assert.Equal(MultiplayerSessionRole.Offline, engine.Role);
        Assert.False(engine.CurrentSession.IsActive);
        Assert.False(engine.TryAuthorizePeerJoin(20001UL, PortalId, WorldSeedHash, out PortalAccessResult stoppedResult));
        Assert.Equal(PortalAccessResult.DeniedPortalNotPublished, stoppedResult);
    }

    [Fact]
    public void UpsertAndRemoveRemotePlayer_UpdatesConnectedCountAndStateInPlace()
    {
        var engine = new PortalMultiplayerSessionEngine();
        Assert.True(engine.StartHosting(
            HostFriendId,
            PortalId,
            ServerPort,
            WorldSeedHash,
            PortalVisibilityScope.PublicServer,
            maxPlayers: 8));

        var peer10Initial = new RemotePlayerState
        {
            FriendId = 30010UL,
            PeerId = 10,
            LastTick = 5UL,
            Position = new Vector3(1f, 2f, 3f),
            Velocity = new Vector3(0.5f, 0f, -0.5f),
            Yaw = 1.25f,
            Pitch = -0.25f,
            HeldMaterialId = 4,
            Flags = (byte)(RemotePlayerFlags.Grounded | RemotePlayerFlags.Mining),
            IsConnected = true
        };

        var peer20 = new RemotePlayerState
        {
            FriendId = 30020UL,
            PeerId = 20,
            LastTick = 6UL,
            Position = new Vector3(8f, 16f, -4f),
            Velocity = new Vector3(0f, -1f, 0f),
            Yaw = 0.5f,
            Pitch = 0.1f,
            HeldMaterialId = 7,
            Flags = (byte)RemotePlayerFlags.Gliding,
            IsConnected = true
        };

        Assert.True(engine.UpsertRemotePlayer(peer10Initial));
        Assert.True(engine.UpsertRemotePlayer(peer20));
        Assert.Equal(2, engine.RemotePlayers.Length);
        Assert.Equal(3, engine.CurrentSession.ConnectedCount);

        // Upsert existing PeerId=10 updates in-place without increasing RemotePlayers count.
        var peer10Updated = peer10Initial;
        peer10Updated.LastTick = 25UL;
        peer10Updated.Position = new Vector3(4f, 5f, 6f);
        Assert.True(engine.UpsertRemotePlayer(peer10Updated));
        Assert.Equal(2, engine.RemotePlayers.Length);
        Assert.Equal(3, engine.CurrentSession.ConnectedCount);

        Assert.True(engine.TryGetRemotePlayer(10, out RemotePlayerState fetched10));
        Assert.Equal(25UL, fetched10.LastTick);
        Assert.Equal(new Vector3(4f, 5f, 6f), fetched10.Position);

        // Remove PeerId=10 -> ConnectedCount drops from 3 to 2, PeerId=20 remains.
        Assert.True(engine.RemoveRemotePlayer(10));
        Assert.False(engine.TryGetRemotePlayer(10, out _));
        Assert.True(engine.TryGetRemotePlayer(20, out RemotePlayerState fetched20));
        Assert.Equal(30020UL, fetched20.FriendId);
        Assert.Equal(1, engine.RemotePlayers.Length);
        Assert.Equal(2, engine.CurrentSession.ConnectedCount);

        // Removing non-existent peer returns false without altering state.
        Assert.False(engine.RemoveRemotePlayer(999));
        Assert.Equal(2, engine.CurrentSession.ConnectedCount);
    }

    [Fact]
    public void RemoteVoxelEditQueue_PreservesStrictFifoOrderingAcrossRingWrapAround()
    {
        var engine = new PortalMultiplayerSessionEngine();

        // Phase 1: Enqueue 300 ops, dequeue 200 to advance head/tail into the ring.
        for (int i = 0; i < 300; i++)
        {
            var op = new RemoteVoxelEditOp
            {
                PeerId = (i % 4) + 1,
                VoxelX = i,
                VoxelY = 64 + (i % 16),
                VoxelZ = -i,
                Sequence = (uint)(i + 1),
                MaterialId = (ushort)((i % 12) + 1),
                IsCarve = (i & 1) == 0
            };
            Assert.True(engine.EnqueueRemoteVoxelEdit(op));
        }
        Assert.Equal(300, engine.PendingVoxelEditCount);

        for (int i = 0; i < 200; i++)
        {
            Assert.True(engine.TryDequeueRemoteVoxelEdit(out RemoteVoxelEditOp dequeued));
            Assert.Equal((uint)(i + 1), dequeued.Sequence);
            Assert.Equal(i, dequeued.VoxelX);
            Assert.Equal(-i, dequeued.VoxelZ);
            Assert.Equal((i & 1) == 0, dequeued.IsCarve);
        }
        Assert.Equal(100, engine.PendingVoxelEditCount);

        // Phase 2: Enqueue 412 more ops so tail wraps past MaxRemoteVoxelEditQueue (512) and fills capacity.
        for (int i = 300; i < 712; i++)
        {
            var op = new RemoteVoxelEditOp
            {
                PeerId = (i % 4) + 1,
                VoxelX = i,
                VoxelY = 64 + (i % 16),
                VoxelZ = -i,
                Sequence = (uint)(i + 1),
                MaterialId = (ushort)((i % 12) + 1),
                IsCarve = (i & 1) == 0
            };
            Assert.True(engine.EnqueueRemoteVoxelEdit(op));
        }
        Assert.Equal(PortalMultiplayerSessionEngine.MaxRemoteVoxelEditQueue, engine.PendingVoxelEditCount);

        // Enqueue past capacity fails and increments DroppedVoxelEditCount.
        Assert.False(engine.EnqueueRemoteVoxelEdit(new RemoteVoxelEditOp { Sequence = 9999u }));
        Assert.Equal(1UL, engine.DroppedVoxelEditCount);

        // Drain remaining 512 ops and verify exact FIFO sequence 201..712.
        for (int i = 200; i < 712; i++)
        {
            Assert.True(engine.TryDequeueRemoteVoxelEdit(out RemoteVoxelEditOp dequeued));
            Assert.Equal((uint)(i + 1), dequeued.Sequence);
            Assert.Equal(i, dequeued.VoxelX);
            Assert.Equal(-i, dequeued.VoxelZ);
        }

        Assert.Equal(0, engine.PendingVoxelEditCount);
        Assert.False(engine.TryDequeueRemoteVoxelEdit(out RemoteVoxelEditOp emptyOp));
        Assert.Equal(0u, emptyOp.Sequence);
    }

    [Fact]
    public void Tick1000_AgesOutStalePeerHeartbeat_MaintainsFiniteState_AndAllocatesZeroBytes()
    {
        var engine = new PortalMultiplayerSessionEngine
        {
            PeerTimeoutTicks = 60UL
        };

        Assert.True(engine.StartHosting(
            HostFriendId,
            PortalId,
            ServerPort,
            WorldSeedHash,
            PortalVisibilityScope.FriendsOnly,
            maxPlayers: 8));

        Assert.True(engine.TryAddFriend("DwarfA", "CHM-AAAA-BBBB-CCCC", "10.0.0.2", 27780, out ulong friendA));
        Assert.True(engine.TryAcceptFriend(friendA));
        Assert.True(engine.TryAddFriend("DwarfB", "CHM-DDDD-EEEE-FFFF", "10.0.0.3", 27781, out ulong friendB));
        Assert.True(engine.TryAcceptFriend(friendB));

        // Warm up JIT / cold branches before measuring GC allocations.
        var stalePeer = new RemotePlayerState
        {
            FriendId = friendA,
            PeerId = 101,
            LastTick = 50UL,
            Position = new Vector3(12f, 40f, -8f),
            Velocity = new Vector3(1.5f, 0f, -0.5f),
            Yaw = 0.75f,
            Pitch = 0.12f,
            HeldMaterialId = 3,
            Flags = (byte)RemotePlayerFlags.Grounded,
            IsConnected = true
        };

        var activePeer = new RemotePlayerState
        {
            FriendId = friendB,
            PeerId = 102,
            LastTick = 50UL,
            Position = new Vector3(-5f, 40f, 12f),
            Velocity = new Vector3(0.25f, 0f, 0.75f),
            Yaw = -1.1f,
            Pitch = -0.05f,
            HeldMaterialId = 5,
            Flags = (byte)RemotePlayerFlags.Mining,
            IsConnected = true
        };

        Assert.True(engine.UpsertRemotePlayer(stalePeer));
        Assert.True(engine.UpsertRemotePlayer(activePeer));

        for (ulong warmTick = 1UL; warmTick <= 60UL; warmTick++)
        {
            activePeer.LastTick = warmTick;
            Assert.True(engine.UpsertRemotePlayer(activePeer));
            Assert.True(engine.TryAuthorizePeerJoin(friendB, PortalId, WorldSeedHash, out _));
            Assert.True(engine.EnqueueRemoteVoxelEdit(new RemoteVoxelEditOp
            {
                PeerId = 102,
                VoxelX = (int)warmTick,
                VoxelY = 40,
                VoxelZ = 12,
                Sequence = (uint)warmTick,
                MaterialId = 5,
                IsCarve = true
            }));
            Assert.True(engine.TryDequeueRemoteVoxelEdit(out _));
            engine.Tick(warmTick);
            _ = engine.CaptureSnapshot();
        }

        // Reset stalePeer.LastTick=60 so timeout occurs strictly during the measured 1,000-tick window (at tick 121).
        stalePeer.LastTick = 60UL;
        stalePeer.IsConnected = true;
        Assert.True(engine.UpsertRemotePlayer(stalePeer));
        Assert.Equal(3, engine.CurrentSession.ConnectedCount);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        bool staleTimedOutDuringRun = false;
        for (ulong tick = 61UL; tick < 1061UL; tick++)
        {
            // Active peer sends deterministic heartbeats every 20 ticks.
            if ((tick % 20UL) == 0UL)
            {
                activePeer.LastTick = tick;
                activePeer.Position += new Vector3(0.1f, 0f, -0.05f);
                activePeer.Yaw = (float)((tick % 360UL) * (Math.PI / 180.0));
                engine.UpsertRemotePlayer(activePeer);
            }

            engine.TryAuthorizePeerJoin(friendB, PortalId, WorldSeedHash, out PortalAccessResult authRes);
            if (authRes != PortalAccessResult.Allowed)
            {
                throw new InvalidOperationException($"Expected Allowed for friendB at tick {tick}, got {authRes}");
            }

            engine.EnqueueRemoteVoxelEdit(new RemoteVoxelEditOp
            {
                PeerId = 102,
                VoxelX = (int)(tick & 0xFF),
                VoxelY = 40,
                VoxelZ = -8,
                Sequence = (uint)tick,
                MaterialId = 5,
                IsCarve = (tick & 1UL) == 0UL
            });
            engine.TryDequeueRemoteVoxelEdit(out _);

            engine.Tick(tick);

            if (tick == 120UL && engine.CurrentSession.ConnectedCount != 3)
            {
                throw new InvalidOperationException($"Stale peer timed out prematurely at boundary tick {tick}.");
            }

            if (tick == 121UL && engine.CurrentSession.ConnectedCount == 2)
            {
                staleTimedOutDuringRun = true;
            }

            PortalMultiplayerSessionSnapshot snap = engine.CaptureSnapshot();
            if (snap.CurrentMicroTick != tick)
            {
                throw new InvalidOperationException($"Snapshot microTick mismatch at {tick}.");
            }
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        long allocatedDelta = allocAfter - allocBefore;

        Assert.Equal(0L, allocatedDelta);
        Assert.True(staleTimedOutDuringRun);
        Assert.Equal(1060UL, engine.CurrentMicroTick);
        Assert.Equal(2, engine.CurrentSession.ConnectedCount);

        Assert.True(engine.TryGetRemotePlayer(101, out RemotePlayerState finalStale));
        Assert.False(finalStale.IsConnected);

        Assert.True(engine.TryGetRemotePlayer(102, out RemotePlayerState finalActive));
        Assert.True(finalActive.IsConnected);

        // Assert zero NaNs or Infinities across all replicated remote player states.
        ReadOnlySpan<RemotePlayerState> players = engine.RemotePlayers;
        for (int i = 0; i < players.Length; i++)
        {
            AssertFinite(players[i].Position);
            AssertFinite(players[i].Velocity);
            Assert.True(float.IsFinite(players[i].Yaw));
            Assert.True(float.IsFinite(players[i].Pitch));
        }
    }

    private static void AssertFinite(Vector3 v)
    {
        Assert.True(float.IsFinite(v.X), $"Expected finite X, got {v.X}");
        Assert.True(float.IsFinite(v.Y), $"Expected finite Y, got {v.Y}");
        Assert.True(float.IsFinite(v.Z), $"Expected finite Z, got {v.Z}");
    }
}
