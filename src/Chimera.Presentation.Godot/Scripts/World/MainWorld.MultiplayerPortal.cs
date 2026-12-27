using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Multiplayer;
using Chimera.Core.Portals;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using Godot;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Real ENet multiplayer transport, portal hosting/joining authorization, persistent friend roster,
/// remote 3D humanoid voxel avatar rendering, and 60Hz replicated voxel edit integration.
/// Uses pure C# <see cref="PortalMultiplayerSessionEngine"/> and lock-free <see cref="DoubleBufferedSnapshot{T}"/>.
/// </summary>
public partial class MainWorld
{
    private const string FriendsJsonPath = "user://chimera_friends.json";
    private const double TransformBroadcastIntervalSeconds = 0.05;
    private const double ModalRefreshIntervalSeconds = 0.25;
    private const double DeniedPeerDisconnectDelaySeconds = 0.25;

    private sealed class MultiplayerPortalSnapshotFrame
    {
        public PortalMultiplayerSessionSnapshot Telemetry;
        public readonly RemotePlayerState[] RemotePlayers = new RemotePlayerState[PortalMultiplayerSessionEngine.MaxRemotePlayers];
        public int RemotePlayerCount;
        public bool Initialized;
    }

    private sealed class FriendPersistenceDocument
    {
        public ulong LocalFriendId { get; set; }
        public List<FriendPersistenceItem> Friends { get; set; } = new();
    }

    private sealed class FriendPersistenceItem
    {
        public string DisplayName { get; set; } = string.Empty;
        public string FriendCode { get; set; } = string.Empty;
        public string EndpointIp { get; set; } = "127.0.0.1";
        public ushort Port { get; set; } = 7777;
        public ulong LinkedPortalId { get; set; }
        public bool IsAccepted { get; set; }
    }

    private sealed class RemoteAvatarVisualSlot
    {
        public int PeerId;
        public HumanoidVoxelRigNode Rig = null!;
        public Label3D Nametag = null!;
        public float WalkPhase;
        public string LastLabelText = string.Empty;
    }

    private readonly PortalMultiplayerSessionEngine _multiplayerSession = new();
    private readonly object _multiplayerSessionLock = new();
    private readonly MultiplayerPortalSnapshotFrame[] _multiplayerSnapshotFrames = { new(), new() };
    private DoubleBufferedSnapshot<MultiplayerPortalSnapshotFrame>? _multiplayerSnapshotBuffer;
    private int _multiplayerSnapshotBufIdx;

    private readonly Dictionary<ulong, string> _friendCodeById = new();
    private readonly Dictionary<int, RemoteAvatarVisualSlot> _remoteAvatarSlots = new();
    private readonly Dictionary<int, ulong> _peerCaravanSeedByPeerId = new();
    private readonly List<int> _staleAvatarPeerIdsScratch = new(PortalMultiplayerSessionEngine.MaxRemotePlayers);
    private readonly List<FriendRosterViewEntry> _modalFriendsScratch = new(PortalMultiplayerSessionEngine.MaxFriends);
    private readonly List<ConnectedPeerViewEntry> _modalPeersScratch = new(PortalMultiplayerSessionEngine.MaxRemotePlayers);
    private readonly List<(int PeerId, double RemainingSeconds)> _pendingDeniedPeerDisconnects = new();
    private readonly DfCaveInEvent[] _mpCaveInScratch = new DfCaveInEvent[16];
    private string _lastCaravanModalStatus = string.Empty;

    private CanvasLayer? _multiplayerPortalCanvas;
    private MultiplayerPortalModal? _multiplayerPortalModal;
    private ENetMultiplayerPeer? _enetPeer;
    private bool _multiplayerInitialized;
    private bool _multiplayerSignalsHooked;
    private bool _joinAuthorizationPending;
    private bool _joinAuthorized;
    private ulong _localFriendId;
    private ulong _localWorldSeedHash;
    private string _localFriendCode = "CHM-0000-0000-0000";
    private ulong _pendingJoinPortalId = 1UL;
    private uint _localVoxelEditSequence;
    private double _transformBroadcastAccum;
    private double _modalRefreshAccum;
    private string _pendingHostPortalTitle = string.Empty;
    private PortalVisibilityScope _pendingHostVisibility = PortalVisibilityScope.PublicServer;
    private bool _pendingHostPortalPublishVerify;

    /// <summary>Initializes session engine, loads <c>user://chimera_friends.json</c>, creates modal, and hooks ENet signals.</summary>
    public void InitMultiplayerPortal()
    {
        if (_multiplayerInitialized) return;

        _localWorldSeedHash = _config.Seed != 0UL ? _config.Seed : 0x3249654F4F44954UL;
        _localFriendId = Mix64Mp(_localWorldSeedHash ^ 0x4348494D504C5231UL);
        if (_localFriendId == 0UL) _localFriendId = 1UL;

        LoadFriendsRosterFromDisk();
        _localFriendCode = PortalMultiplayerSessionEngine.ComputeFriendCode(_localFriendId, _localWorldSeedHash);

        _multiplayerSnapshotBuffer ??= new DoubleBufferedSnapshot<MultiplayerPortalSnapshotFrame>(_multiplayerSnapshotFrames[0]);
        PublishMultiplayerSnapshot();

        EnsureMultiplayerModalCreated();
        HookMultiplayerSignals();
        RefreshModalRosterAndStatus();
        _multiplayerInitialized = true;
    }

    /// <summary>Toggles the centered <see cref="MultiplayerPortalModal"/>.</summary>
    public void ToggleMultiplayerPortalModal()
    {
        if (!_multiplayerInitialized) InitMultiplayerPortal();
        RefreshModalRosterAndStatus();
        _multiplayerPortalModal?.Toggle();
    }

    /// <summary>Main-thread update: broadcasts hero transform at 20Hz, updates 3D remote friend avatars, and refreshes modal.</summary>
    public void ProcessMultiplayerPortal(double delta)
    {
        if (!_multiplayerInitialized) return;

        ProcessPendingDeniedPeerDisconnects(delta);
        UpdateRemoteFriendAvatars(delta);

        MultiplayerSessionRole role;
        bool isAuthorized;
        lock (_multiplayerSessionLock)
        {
            role = _multiplayerSession.Role;
            isAuthorized = _joinAuthorized;
        }

        if (role == MultiplayerSessionRole.Host || (role == MultiplayerSessionRole.Client && isAuthorized))
        {
            _transformBroadcastAccum += delta;
            if (_transformBroadcastAccum >= TransformBroadcastIntervalSeconds)
            {
                _transformBroadcastAccum = 0.0;
                BroadcastLocalHeroTransform();
            }
        }

        if (_multiplayerPortalModal != null && _multiplayerPortalModal.IsOpen)
        {
            _modalRefreshAccum += delta;
            if (_modalRefreshAccum >= ModalRefreshIntervalSeconds)
            {
                _modalRefreshAccum = 0.0;
                RefreshModalPeersAndStatusOnly();
            }
        }
    }

    /// <summary>60Hz worker hook: ticks session heartbeat, applies queued <see cref="RemoteVoxelEditOp"/>s, and publishes snapshot.</summary>
    public void StepMultiplayerPortalOnWorker(ulong microTick)
    {
        if (!_multiplayerInitialized) return;

        if (_pendingHostPortalPublishVerify && _portalsAndGuildInitialized)
        {
            EnsureHostedPortalPublishedOnWorker();
        }

        lock (_multiplayerSessionLock)
        {
            _multiplayerSession.Tick(microTick);
            while (_multiplayerSession.TryDequeueRemoteVoxelEdit(out RemoteVoxelEditOp op))
            {
                ApplyRemoteVoxelEditOnWorker(in op);
            }
            PublishMultiplayerSnapshot();
        }
    }

    /// <summary>Broadcasts a local player voxel carve or placement across the active ENet portal session.</summary>
    public void BroadcastLocalVoxelEdit(int vx, int vy, int vz, ushort matId, bool isCarve)
    {
        if (!_multiplayerInitialized || _enetPeer == null) return;

        MultiplayerSessionRole role;
        bool authorized;
        lock (_multiplayerSessionLock)
        {
            role = _multiplayerSession.Role;
            authorized = _joinAuthorized;
        }

        if (role == MultiplayerSessionRole.Offline || (role == MultiplayerSessionRole.Client && !authorized)) return;

        uint seq = ++_localVoxelEditSequence;
        if (role == MultiplayerSessionRole.Host)
        {
            Rpc(MethodName.SyncVoxelEditRpc, vx, vy, vz, matId, isCarve, seq);
        }
        else
        {
            RpcId(1, MethodName.SyncVoxelEditRpc, vx, vy, vz, matId, isCarve, seq);
        }
    }

    /// <summary>Command Chat handler for <c>/multiplayer</c>, <c>/friends</c>, <c>/hostportal</c>, <c>/joinportal</c>, <c>/addfriend</c>.</summary>
    public bool HandleMultiplayerPortalCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        string verb = parts[0].ToLowerInvariant();
        if (verb is not ("/multiplayer" or "/friends" or "/hostportal" or "/joinportal" or "/addfriend")) return false;
        if (!_multiplayerInitialized) InitMultiplayerPortal();

        return verb switch
        {
            "/multiplayer" => HandleMultiplayerVerb(parts),
            "/friends" => HandleFriendsVerb(parts),
            "/hostportal" => HandleHostPortalVerb(parts),
            "/joinportal" => HandleJoinPortalVerb(parts),
            "/addfriend" => HandleAddFriendVerb(parts),
            _ => false
        };
    }

    private bool HandleMultiplayerVerb(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "toggle";
        switch (sub)
        {
            case "status":
                PortalMultiplayerSessionSnapshot snap = _multiplayerSnapshotBuffer?.Current.Telemetry ?? default;
                _commandChat?.AddLogMessage(
                    $"[color=#4fc3f7]🌐 Multiplayer:[/color] Role={snap.Role} | FriendId=0x{_localFriendId:X16} | Code={_localFriendCode} | " +
                    $"Portal=#{snap.Session.PortalId} ({snap.Session.Visibility}) | Peers={snap.RemotePlayerCount} | Friends={snap.AcceptedFriendCount}/{snap.FriendCount}");
                return true;
            case "stop":
            case "disconnect":
                StopMultiplayerSession("Disconnected via command.");
                return true;
            case "open":
                if (_multiplayerPortalModal != null && !_multiplayerPortalModal.IsOpen) ToggleMultiplayerPortalModal();
                return true;
            case "close":
                if (_multiplayerPortalModal != null && _multiplayerPortalModal.IsOpen) ToggleMultiplayerPortalModal();
                return true;
            default:
                ToggleMultiplayerPortalModal();
                return true;
        }
    }

    private bool HandleFriendsVerb(string[] parts)
    {
        if (parts.Length < 2) { LogFriendsRosterToChat(); return true; }
        string sub = parts[1].ToLowerInvariant();
        if (sub == "open") { if (_multiplayerPortalModal != null && !_multiplayerPortalModal.IsOpen) ToggleMultiplayerPortalModal(); return true; }
        if ((sub == "accept" || sub == "remove") && parts.Length >= 3)
        {
            ulong fid = ResolveFriendIdArg(parts[2]);
            if (fid == 0UL) _commandChat?.AddLogMessage($"[color=#ffb74d]Friends:[/color] Could not find friend '{parts[2]}'.");
            else if (sub == "accept") AcceptFriend(fid);
            else RemoveFriend(fid);
            return true;
        }
        LogFriendsRosterToChat();
        return true;
    }

    private bool HandleHostPortalVerb(string[] parts)
    {
        ushort port = parts.Length >= 2 && ushort.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort p) && p > 0 ? p : (ushort)7777;
        PortalVisibilityScope vis = parts.Length >= 3 && parts[2].StartsWith("friend", StringComparison.OrdinalIgnoreCase)
            ? PortalVisibilityScope.FriendsOnly
            : PortalVisibilityScope.PublicServer;
        int maxPlayers = parts.Length >= 4 && int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) ? Math.Clamp(m, 2, 16) : 8;
        string title = parts.Length >= 5 ? string.Join(' ', parts, 4, parts.Length - 4) : "Chimera Colony Portal";
        HostPortal(title, port, vis, maxPlayers);
        return true;
    }

    private bool HandleJoinPortalVerb(string[] parts)
    {
        if (parts.Length < 2 || !MultiplayerPortalModal.TryParseEndpoint(parts[1], 7777, out string ip, out ushort port))
        {
            _commandChat?.AddLogMessage("[color=#ffb74d]Usage:[/color] /joinportal <ip[:port]> [portalId]");
            return true;
        }
        ulong portalId = parts.Length >= 3 && ulong.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong pid) && pid > 0UL ? pid : 1UL;
        JoinPortal(ip, port, portalId);
        return true;
    }

    private bool HandleAddFriendVerb(string[] parts)
    {
        if (parts.Length < 4)
        {
            _commandChat?.AddLogMessage("[color=#ffb74d]Usage:[/color] /addfriend <name> <friendCode> <ip[:port]>");
            return true;
        }
        if (!MultiplayerPortalModal.TryParseEndpoint(parts[3], 7777, out string ip, out ushort port))
        {
            _commandChat?.AddLogMessage("[color=#ffb74d]/addfriend:[/color] Invalid IP:Port endpoint.");
            return true;
        }
        AddFriend(parts[1], parts[2], ip, port);
        return true;
    }

    private void EnsureMultiplayerModalCreated()
    {
        if (_multiplayerPortalModal != null) return;

        _multiplayerPortalCanvas = new CanvasLayer { Name = "MultiplayerPortalCanvas", Layer = 95 };
        _multiplayerPortalModal = new MultiplayerPortalModal { Name = "MultiplayerPortalModal" };

        _multiplayerPortalModal.OnHostPortalRequested += HostPortal;
        _multiplayerPortalModal.OnStopHostingRequested += () => StopMultiplayerSession("Stopped hosting portal.");
        _multiplayerPortalModal.OnAddFriendRequested += AddFriend;
        _multiplayerPortalModal.OnAcceptFriendRequested += AcceptFriend;
        _multiplayerPortalModal.OnRemoveFriendRequested += RemoveFriend;
        _multiplayerPortalModal.OnJoinPortalRequested += JoinPortal;
        _multiplayerPortalModal.OnDisconnectRequested += () => StopMultiplayerSession("Disconnected from portal.");
        _multiplayerPortalModal.OnSendCaravanRequested += SendCaravanViaPortal;
        _multiplayerPortalModal.OnModalToggled += (isOpen) =>
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = isOpen || _isPaused;
                if (!isOpen && !_isPaused && _cameraController.Mode != CameraMode.CommanderOrbit)
                {
                    Input.MouseMode = Input.MouseModeEnum.Captured;
                }
            }
        };

        _multiplayerPortalCanvas.AddChild(_multiplayerPortalModal);
        AddChild(_multiplayerPortalCanvas);
    }

    private void HookMultiplayerSignals()
    {
        if (_multiplayerSignalsHooked || Multiplayer == null) return;
        Multiplayer.PeerConnected += OnMultiplayerPeerConnected;
        Multiplayer.PeerDisconnected += OnMultiplayerPeerDisconnected;
        Multiplayer.ConnectedToServer += OnMultiplayerConnectedToServer;
        Multiplayer.ConnectionFailed += OnMultiplayerConnectionFailed;
        Multiplayer.ServerDisconnected += OnMultiplayerServerDisconnected;
        _multiplayerSignalsHooked = true;
    }

    private void HostPortal(string title, ushort port, PortalVisibilityScope visibility, int maxPlayers)
    {
        CloseActivePeerOnly();
        var enet = new ENetMultiplayerPeer();
        Error err = enet.CreateServer(port, Math.Clamp(maxPlayers, 2, 16));
        if (err != Error.Ok)
        {
            SetModalStatus($"Status: Failed to host ENet server on UDP :{port} ({err})", false, false);
            _commandChat?.AddLogMessage($"[color=#ef5350]🌐 Host failed:[/color] ENet CreateServer(:{port}) returned {err}.");
            return;
        }

        _enetPeer = enet;
        Multiplayer.MultiplayerPeer = enet;

        uint portalId = PredictNextWorldPortalId();
        lock (_multiplayerSessionLock)
        {
            _multiplayerSession.StartHosting(_localFriendId, portalId, port, _localWorldSeedHash, visibility, maxPlayers);
            _joinAuthorizationPending = false;
            _joinAuthorized = true;
        }

        string cleanTitle = string.IsNullOrWhiteSpace(title) ? "Chimera Colony Portal" : title.Trim();
        string slug = cleanTitle.ToLowerInvariant().Replace(' ', '-');
        _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(
            PortalsGuildRequestKind.CreateCommunityPortal, FloatA: -9.81f, FloatB: 0.88f, TextA: cleanTitle));
        _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(
            PortalsGuildRequestKind.PublishPortal, TargetId: portalId, Scope: visibility, TextA: slug));

        _pendingHostPortalTitle = cleanTitle;
        _pendingHostVisibility = visibility;
        _pendingHostPortalPublishVerify = true;

        RefreshModalRosterAndStatus();
        _commandChat?.AddLogMessage(
            $"[color=#66bb6a]🌐 Hosting Portal #{portalId}:[/color] '{cleanTitle}' on UDP :{port} ({visibility}, Max={maxPlayers}). Share Code: [b]{_localFriendCode}[/b]");
    }

    private void JoinPortal(string ip, ushort port, ulong portalId)
    {
        CloseActivePeerOnly();
        if (portalId == 0UL) portalId = 1UL;
        string targetIp = ip.Equals("localhost", StringComparison.OrdinalIgnoreCase) ? "127.0.0.1" : ip.Trim();

        lock (_multiplayerSessionLock)
        {
            if (!_multiplayerSession.TryBeginJoin(_localFriendId, portalId, _localWorldSeedHash, out PortalAccessResult preCheck))
            {
                SetModalStatus($"Status: Join rejected locally ({preCheck})", false, false);
                _commandChat?.AddLogMessage($"[color=#ef5350]🌐 Join rejected:[/color] {preCheck}");
                return;
            }
        }

        var enet = new ENetMultiplayerPeer();
        Error err = enet.CreateClient(targetIp, port);
        if (err != Error.Ok)
        {
            lock (_multiplayerSessionLock) { _multiplayerSession.StopSession(); }
            SetModalStatus($"Status: ENet CreateClient({targetIp}:{port}) failed ({err})", false, false);
            _commandChat?.AddLogMessage($"[color=#ef5350]🌐 Connect failed:[/color] {targetIp}:{port} -> {err}");
            return;
        }

        _enetPeer = enet;
        Multiplayer.MultiplayerPeer = enet;
        _pendingJoinPortalId = portalId;
        _joinAuthorizationPending = true;
        _joinAuthorized = false;

        SetModalStatus($"Status: Connecting to {targetIp}:{port} (Portal #{portalId})...", false, true);
        _commandChat?.AddLogMessage($"[color=#4fc3f7]🌐 Connecting:[/color] {targetIp}:{port} (Portal #{portalId})...");
    }

    private void StopMultiplayerSession(string reason)
    {
        CloseActivePeerOnly();
        lock (_multiplayerSessionLock) { _multiplayerSession.StopSession(); }
        _joinAuthorizationPending = false;
        _joinAuthorized = false;
        _pendingHostPortalPublishVerify = false;
        _pendingDeniedPeerDisconnects.Clear();
        _peerCaravanSeedByPeerId.Clear();
        _lastCaravanModalStatus = string.Empty;
        ClearAllRemoteAvatars();

        RefreshModalRosterAndStatus(reason);
        _commandChat?.AddLogMessage($"[color=#b0bec5]🌐 Multiplayer:[/color] {reason}");
    }

    private void CloseActivePeerOnly()
    {
        if (_enetPeer != null)
        {
            try { _enetPeer.Close(); } catch { }
            _enetPeer = null;
        }
        if (Multiplayer != null) Multiplayer.MultiplayerPeer = null;
    }

    private void AddFriend(string displayName, string friendCode, string ip, ushort port)
    {
        bool added;
        ulong friendId;
        lock (_multiplayerSessionLock)
        {
            added = _multiplayerSession.TryAddFriend(displayName, friendCode, ip, port, out friendId);
            if (added) _friendCodeById[friendId] = friendCode.Trim();
        }

        if (!added)
        {
            _commandChat?.AddLogMessage($"[color=#ffb74d]Friends:[/color] Failed to add '{displayName}' (duplicate code or invalid IP '{ip}').");
            SetModalStatus("Status: Could not add friend (duplicate code or invalid IPv4).", false, false);
            return;
        }

        SaveFriendsRosterToDisk();
        RefreshModalRosterAndStatus();
        _commandChat?.AddLogMessage($"[color=#81c784]👥 Friend Added:[/color] {displayName} ({friendCode}) @ {ip}:{port} [Pending]");
    }

    private void AcceptFriend(ulong friendId)
    {
        bool ok;
        lock (_multiplayerSessionLock) { ok = _multiplayerSession.TryAcceptFriend(friendId); }
        if (ok)
        {
            SaveFriendsRosterToDisk();
            RefreshModalRosterAndStatus();
            _commandChat?.AddLogMessage($"[color=#81c784]👥 Friend Accepted:[/color] 0x{friendId:X16}");
        }
    }

    private void RemoveFriend(ulong friendId)
    {
        bool ok;
        lock (_multiplayerSessionLock)
        {
            ok = _multiplayerSession.TryRemoveFriend(friendId);
            if (ok) _friendCodeById.Remove(friendId);
        }
        if (ok)
        {
            SaveFriendsRosterToDisk();
            RefreshModalRosterAndStatus();
            _commandChat?.AddLogMessage($"[color=#ff8a65]👥 Friend Removed:[/color] 0x{friendId:X16}");
        }
    }

    private void OnMultiplayerPeerConnected(long peerId) => GD.Print($"[MultiplayerPortal] ENet peer connected: #{peerId}");

    private void OnMultiplayerPeerDisconnected(long peerId)
    {
        int pid = (int)peerId;
        lock (_multiplayerSessionLock)
        {
            if (_multiplayerSession.TryGetRemotePlayer(pid, out RemotePlayerState removed))
            {
                _multiplayerSession.TryUpdateFriendPresence(removed.FriendId, false, 0UL);
            }
            _multiplayerSession.RemoveRemotePlayer(pid);
        }
        _peerCaravanSeedByPeerId.Remove(pid);
        HideRemoteAvatar(pid);
        _commandChat?.AddLogMessage($"[color=#b0bec5]🌐 Peer #{pid} disconnected.[/color]");
    }

    private void OnMultiplayerConnectedToServer()
    {
        _commandChat?.AddLogMessage($"[color=#4fc3f7]🌐 Connected to host:[/color] Requesting authorization for Portal #{_pendingJoinPortalId}...");
        RpcId(1, MethodName.RequestJoinPortalRpc, _localFriendId, _localFriendCode, _pendingJoinPortalId, _localWorldSeedHash);
    }

    private void OnMultiplayerConnectionFailed() => StopMultiplayerSession("ENet connection failed.");
    private void OnMultiplayerServerDisconnected() => StopMultiplayerSession("Host server disconnected.");

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestJoinPortalRpc(ulong peerFriendId, string friendCode, ulong portalId, ulong worldSeedHash)
    {
        if (Multiplayer == null || !Multiplayer.IsServer()) return;
        int senderPeerId = Multiplayer.GetRemoteSenderId();

        PortalAccessResult result;
        ulong effectiveFriendId;
        lock (_multiplayerSessionLock)
        {
            effectiveFriendId = ResolveIncomingFriendIdLocked(peerFriendId, friendCode);
            if (_multiplayerSession.TryAuthorizePeerJoin(effectiveFriendId, portalId, worldSeedHash, out result))
            {
                _multiplayerSession.UpsertRemotePlayer(new RemotePlayerState
                {
                    FriendId = effectiveFriendId,
                    LastTick = _multiplayerSession.CurrentMicroTick,
                    Position = _heroKinematicBody.Position,
                    Velocity = SVector3.Zero,
                    PeerId = senderPeerId,
                    IsConnected = true
                });
                _multiplayerSession.TryUpdateFriendPresence(effectiveFriendId, true, portalId);
            }
        }

        RpcId(senderPeerId, MethodName.JoinPortalDecisionRpc, (int)result, portalId, _localWorldSeedHash);
        if (result == PortalAccessResult.Allowed)
        {
            ulong hostCaravanSeed = GetOrEnsureLocalCaravanSeed();
            RpcId(senderPeerId, MethodName.AnnounceCaravanSeedRpc, hostCaravanSeed);
            _commandChat?.AddLogMessage($"[color=#81c784]🌐 Authorized Peer #{senderPeerId}:[/color] FriendId=0x{effectiveFriendId:X16} joined Portal #{portalId}.");
        }
        else
        {
            _commandChat?.AddLogMessage($"[color=#ef5350]🌐 Denied Peer #{senderPeerId}:[/color] {result} (FriendId=0x{effectiveFriendId:X16}).");
            _pendingDeniedPeerDisconnects.Add((senderPeerId, DeniedPeerDisconnectDelaySeconds));
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void JoinPortalDecisionRpc(int resultCode, ulong portalId, ulong hostSeedHash)
    {
        PortalAccessResult result = Enum.IsDefined(typeof(PortalAccessResult), resultCode)
            ? (PortalAccessResult)resultCode
            : PortalAccessResult.DeniedPortalNotPublished;

        if (result == PortalAccessResult.Allowed)
        {
            _joinAuthorizationPending = false;
            _joinAuthorized = true;
            lock (_multiplayerSessionLock)
            {
                _multiplayerSession.UpsertRemotePlayer(new RemotePlayerState
                {
                    FriendId = _multiplayerSession.CurrentSession.HostFriendId,
                    LastTick = _multiplayerSession.CurrentMicroTick,
                    Position = _heroKinematicBody.Position,
                    PeerId = 1,
                    IsConnected = true
                });
            }
            ulong clientCaravanSeed = GetOrEnsureLocalCaravanSeed(avoidSeed: hostSeedHash);
            RpcId(1, MethodName.AnnounceCaravanSeedRpc, clientCaravanSeed);
            RefreshModalRosterAndStatus($"Status: Connected to Portal #{portalId} (Seed 0x{hostSeedHash:X16})");
            _commandChat?.AddLogMessage($"[color=#66bb6a]🌐 Joined Portal #{portalId}![/color] Host seed parity verified (0x{hostSeedHash:X16}).");
        }
        else
        {
            StopMultiplayerSession($"Join denied by host: {result}");
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void SyncPlayerTransformRpc(Vector3 pos, Vector3 vel, float yaw, float pitch, ushort heldMat, byte flags, ulong tick)
    {
        if (Multiplayer == null) return;
        int senderPeerId = Multiplayer.GetRemoteSenderId();
        if (senderPeerId <= 0) return;

        ulong friendId = 0UL;
        bool shouldRelay = false;
        lock (_multiplayerSessionLock)
        {
            if (Multiplayer.IsServer())
            {
                if (!_multiplayerSession.TryGetRemotePlayer(senderPeerId, out RemotePlayerState existing)) return;
                friendId = existing.FriendId;
                shouldRelay = true;
            }
            else if (_multiplayerSession.TryGetRemotePlayer(senderPeerId, out RemotePlayerState existing))
            {
                friendId = existing.FriendId;
            }

            _multiplayerSession.UpsertRemotePlayer(BuildRemotePlayerState(
                senderPeerId, friendId, new SVector3(pos.X, pos.Y, pos.Z), new SVector3(vel.X, vel.Y, vel.Z),
                yaw, pitch, heldMat, flags));
        }

        if (shouldRelay)
        {
            int[] peerIds = Multiplayer.GetPeers();
            for (int i = 0; i < peerIds.Length; i++)
            {
                if (peerIds[i] != senderPeerId && peerIds[i] > 1)
                    RpcId(peerIds[i], MethodName.RelayRemotePlayerTransformRpc, senderPeerId, friendId, pos, vel, yaw, pitch, heldMat, flags, tick);
            }
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RelayRemotePlayerTransformRpc(int sourcePeerId, ulong friendId, Vector3 pos, Vector3 vel, float yaw, float pitch, ushort heldMat, byte flags, ulong tick)
    {
        if (Multiplayer == null || Multiplayer.IsServer()) return;
        if (sourcePeerId <= 0 || sourcePeerId == Multiplayer.GetUniqueId()) return;

        lock (_multiplayerSessionLock)
        {
            _multiplayerSession.UpsertRemotePlayer(BuildRemotePlayerState(
                sourcePeerId, friendId, new SVector3(pos.X, pos.Y, pos.Z), new SVector3(vel.X, vel.Y, vel.Z),
                yaw, pitch, heldMat, flags));
        }
    }

    private RemotePlayerState BuildRemotePlayerState(int peerId, ulong friendId, SVector3 pos, SVector3 vel, float yaw, float pitch, ushort heldMat, byte flags) => new()
    {
        FriendId = friendId, LastTick = _multiplayerSession.CurrentMicroTick,
        Position = pos, Velocity = vel, PeerId = peerId,
        Yaw = yaw, Pitch = pitch, HeldMaterialId = heldMat, Flags = flags, IsConnected = true
    };

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncVoxelEditRpc(int vx, int vy, int vz, ushort matId, bool isCarve, uint seq)
    {
        if (Multiplayer == null) return;
        int senderPeerId = Multiplayer.GetRemoteSenderId();
        if (senderPeerId <= 0) return;

        bool relay = false;
        lock (_multiplayerSessionLock)
        {
            if (Multiplayer.IsServer())
            {
                if (!_multiplayerSession.TryGetRemotePlayer(senderPeerId, out _)) return;
                relay = true;
            }
            _multiplayerSession.EnqueueRemoteVoxelEdit(new RemoteVoxelEditOp
            {
                PeerId = senderPeerId,
                VoxelX = vx,
                VoxelY = vy,
                VoxelZ = vz,
                Sequence = seq,
                MaterialId = matId,
                IsCarve = isCarve
            });
        }

        if (relay)
        {
            int[] peerIds = Multiplayer.GetPeers();
            for (int i = 0; i < peerIds.Length; i++)
            {
                if (peerIds[i] != senderPeerId && peerIds[i] > 1)
                {
                    RpcId(peerIds[i], MethodName.SyncVoxelEditRpc, vx, vy, vz, matId, isCarve, seq);
                }
            }
        }
    }

    private ulong GetOrEnsureLocalCaravanSeed(ulong? avoidSeed = null)
    {
        if (!_coopAirshipAndGateInitialized)
        {
            InitializeCoopAirshipAndGateSync();
        }

        lock (_coopAirshipAndGateLock)
        {
            if (avoidSeed.HasValue
                && _portalCaravanSyncEngine.LocalWorldSeed == avoidSeed.Value
                && _portalCaravanSyncEngine.OutboundLedger.Length == 0
                && _portalCaravanSyncEngine.GetTelemetrySnapshot().SettledInboundCount == 0)
            {
                int uid = Multiplayer != null ? Multiplayer.GetUniqueId() : 2;
                ulong distinctSeed = avoidSeed.Value ^ Mix64Mp((ulong)(uint)uid ^ _localFriendId);
                if (distinctSeed == 0UL || distinctSeed == avoidSeed.Value)
                {
                    distinctSeed = avoidSeed.Value ^ 0xC4A7A5A95A5A5A5AUL;
                }

                _portalCaravanSyncEngine.Initialize(distinctSeed);
                _portalCaravanSyncEngine.TrySeedLocalGood(MaterialId.MetalIron, 24);
                _portalCaravanSyncEngine.TrySeedLocalGood(MaterialId.MetalSteel, 12);
                _portalCaravanSyncEngine.TrySeedLocalGood(MaterialId.WoodOak, 32);
                _portalCaravanSyncEngine.TryRegisterLocalColonist(101UL, new FixedString64("Urist Gatewarden"), 78.0f, 0.96f, distinctSeed ^ 0xA11CEUL);
                _portalCaravanSyncEngine.TryRegisterLocalColonist(102UL, new FixedString64("Kogan Skyrigger"), 72.5f, 0.92f, distinctSeed ^ 0xB0B0UL);
                ProjectCoopAirshipAndGateSnapshotLocked((ulong)_currentSimMicroTick);
            }

            return _portalCaravanSyncEngine.LocalWorldSeed;
        }
    }

    private void SendCaravanViaPortal(MaterialId material, int quantity)
    {
        if (Multiplayer == null || _enetPeer == null)
        {
            _lastCaravanModalStatus = "Offline: connect or host a portal before sending a caravan.";
            RefreshModalPeersAndStatusOnly();
            return;
        }

        if (!_coopAirshipAndGateInitialized)
        {
            InitializeCoopAirshipAndGateSync();
        }

        int targetPeerId = 0;
        ulong destSeed = 0UL;
        if (Multiplayer.IsServer())
        {
            foreach (var kvp in _peerCaravanSeedByPeerId)
            {
                if (kvp.Key > 1 && kvp.Value != 0UL)
                {
                    targetPeerId = kvp.Key;
                    destSeed = kvp.Value;
                    break;
                }
            }
        }
        else if (_peerCaravanSeedByPeerId.TryGetValue(1, out ulong hostSeed) && hostSeed != 0UL)
        {
            targetPeerId = 1;
            destSeed = hostSeed;
        }
        else
        {
            foreach (var kvp in _peerCaravanSeedByPeerId)
            {
                if (kvp.Value != 0UL)
                {
                    targetPeerId = kvp.Key;
                    destSeed = kvp.Value;
                    break;
                }
            }
        }

        if (targetPeerId <= 0 || destSeed == 0UL)
        {
            _lastCaravanModalStatus = "No remote peer caravan ledger ready yet.";
            RefreshModalPeersAndStatusOnly();
            _commandChat?.AddLogMessage("[color=#ffb74d]🌀 Portal Caravan:[/color] No connected peer caravan seed available.");
            return;
        }

        ulong tick = (ulong)_currentSimMicroTick;
        PortalCaravanManifest manifest;
        bool dispatched;
        lock (_coopAirshipAndGateLock)
        {
            Span<PortalCaravanGoodEntry> goodsReq = stackalloc PortalCaravanGoodEntry[1];
            goodsReq[0] = new PortalCaravanGoodEntry
            {
                Material = material,
                QuantityUnits = Math.Clamp(quantity, 1, 10000),
            };

            dispatched = _portalCaravanSyncEngine.TryDispatchCaravan(
                destSeed,
                goodsReq,
                ReadOnlySpan<ulong>.Empty,
                tick,
                out manifest);
            ProjectCoopAirshipAndGateSnapshotLocked(tick);
        }

        if (!dispatched)
        {
            _lastCaravanModalStatus = $"Dispatch rejected: insufficient {material} (x{quantity}).";
            RefreshModalPeersAndStatusOnly();
            _commandChat?.AddLogMessage($"[color=#ff8a65]🌀 Portal Caravan:[/color] Rejected dispatch of {quantity}x {material}.");
            return;
        }

        int goodCount = Math.Clamp(manifest.GoodCount, 0, PortalCaravanSyncEngine.MaxGoodsPerCaravan);
        int[] goodMats = new int[goodCount];
        int[] goodQtys = new int[goodCount];
        float[] goodMasses = new float[goodCount];
        for (int i = 0; i < goodCount; i++)
        {
            goodMats[i] = (int)manifest.Goods[i].Material;
            goodQtys[i] = manifest.Goods[i].QuantityUnits;
            goodMasses[i] = manifest.Goods[i].MassKg;
        }

        int colCount = Math.Clamp(manifest.ColonistCount, 0, PortalCaravanSyncEngine.MaxColonistsPerCaravan);
        long[] colIds = new long[colCount];
        string[] colNames = new string[colCount];
        float[] colMasses = new float[colCount];
        float[] colVitalities = new float[colCount];
        long[] colLineages = new long[colCount];
        for (int i = 0; i < colCount; i++)
        {
            colIds[i] = unchecked((long)manifest.Colonists[i].ColonistId);
            colNames[i] = manifest.Colonists[i].Name.ToString();
            colMasses[i] = manifest.Colonists[i].BodyMassKg;
            colVitalities[i] = manifest.Colonists[i].Vitality01;
            colLineages[i] = unchecked((long)manifest.Colonists[i].LineageHash);
        }

        int rpcTargetPeer = Multiplayer.IsServer() ? targetPeerId : 1;
        RpcId(
            rpcTargetPeer,
            MethodName.SyncCaravanManifestRpc,
            manifest.SequenceNumber,
            manifest.SourceSeed,
            manifest.DestinationSeed,
            manifest.ManifestHash,
            manifest.DispatchedMicroTick,
            manifest.TotalGoodsMassKg,
            manifest.TotalColonistMassKg,
            goodMats,
            goodQtys,
            goodMasses,
            colIds,
            colNames,
            colMasses,
            colVitalities,
            colLineages);

        _lastCaravanModalStatus = $"Dispatched Seq #{manifest.SequenceNumber} ({quantity}x {material}, {manifest.TotalMassKg:F1}kg) -> Peer #{targetPeerId}";
        RefreshModalPeersAndStatusOnly();
        _commandChat?.AddLogMessage(
            $"[color=#ce93d8]🌀 Portal Caravan Sent:[/color] Seq #{manifest.SequenceNumber} ({quantity}x {material}, {manifest.TotalMassKg:F1}kg) -> {destSeed:X} [Hash {manifest.ManifestHash:X16}].");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void AnnounceCaravanSeedRpc(ulong caravanSeed)
    {
        if (Multiplayer == null || caravanSeed == 0UL) return;
        int senderPeerId = Multiplayer.GetRemoteSenderId();
        if (senderPeerId <= 0) return;

        if (Multiplayer.IsServer())
        {
            lock (_multiplayerSessionLock)
            {
                if (!_multiplayerSession.TryGetRemotePlayer(senderPeerId, out _)) return;
            }
        }

        _peerCaravanSeedByPeerId[senderPeerId] = caravanSeed;
        if (_multiplayerPortalModal != null && _multiplayerPortalModal.IsOpen)
        {
            RefreshModalPeersAndStatusOnly();
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncCaravanManifestRpc(
        ulong sequenceNumber,
        ulong sourceSeed,
        ulong destinationSeed,
        ulong manifestHash,
        ulong dispatchedMicroTick,
        float totalGoodsMassKg,
        float totalColonistMassKg,
        int[] goodMats,
        int[] goodQtys,
        float[] goodMasses,
        long[] colIds,
        string[] colNames,
        float[] colMasses,
        float[] colVitalities,
        long[] colLineages)
    {
        if (Multiplayer == null) return;
        int senderPeerId = Multiplayer.GetRemoteSenderId();
        if (senderPeerId <= 0) return;

        if (Multiplayer.IsServer())
        {
            lock (_multiplayerSessionLock)
            {
                if (!_multiplayerSession.TryGetRemotePlayer(senderPeerId, out _)) return;
            }
        }

        if (!_coopAirshipAndGateInitialized)
        {
            InitializeCoopAirshipAndGateSync();
        }

        ulong localCaravanSeed;
        lock (_coopAirshipAndGateLock)
        {
            localCaravanSeed = _portalCaravanSyncEngine.LocalWorldSeed;
        }

        if (Multiplayer.IsServer() && destinationSeed != localCaravanSeed)
        {
            foreach (var kvp in _peerCaravanSeedByPeerId)
            {
                if (kvp.Key != senderPeerId && kvp.Value == destinationSeed)
                {
                    RpcId(
                        kvp.Key,
                        MethodName.SyncCaravanManifestRpc,
                        sequenceNumber,
                        sourceSeed,
                        destinationSeed,
                        manifestHash,
                        dispatchedMicroTick,
                        totalGoodsMassKg,
                        totalColonistMassKg,
                        goodMats,
                        goodQtys,
                        goodMasses,
                        colIds,
                        colNames,
                        colMasses,
                        colVitalities,
                        colLineages);
                    return;
                }
            }
        }

        int gCount = goodMats != null && goodQtys != null && goodMasses != null
            ? Math.Min(PortalCaravanSyncEngine.MaxGoodsPerCaravan, Math.Min(goodMats.Length, Math.Min(goodQtys.Length, goodMasses.Length)))
            : 0;
        int cCount = colIds != null && colNames != null && colMasses != null && colVitalities != null && colLineages != null
            ? Math.Min(PortalCaravanSyncEngine.MaxColonistsPerCaravan, Math.Min(colIds.Length, Math.Min(colNames.Length, Math.Min(colMasses.Length, Math.Min(colVitalities.Length, colLineages.Length)))))
            : 0;

        var manifest = new PortalCaravanManifest
        {
            SequenceNumber = sequenceNumber,
            SourceSeed = sourceSeed,
            DestinationSeed = destinationSeed,
            ManifestHash = manifestHash,
            DispatchedMicroTick = dispatchedMicroTick,
            SettledMicroTick = 0UL,
            GoodCount = gCount,
            ColonistCount = cCount,
            TotalGoodsMassKg = totalGoodsMassKg,
            TotalColonistMassKg = totalColonistMassKg,
            Status = CaravanSyncStatus.InTransit,
        };

        for (int i = 0; i < gCount; i++)
        {
            MaterialId mat = Enum.IsDefined(typeof(MaterialId), (ushort)goodMats![i])
                ? (MaterialId)goodMats[i]
                : MaterialId.None;
            manifest.Goods[i] = new PortalCaravanGoodEntry
            {
                Material = mat,
                QuantityUnits = goodQtys![i],
                MassKg = goodMasses![i],
            };
        }

        for (int i = 0; i < cCount; i++)
        {
            manifest.Colonists[i] = new PortalCaravanColonistEntry
            {
                ColonistId = unchecked((ulong)colIds![i]),
                Name = new FixedString64(colNames![i] ?? string.Empty),
                BodyMassKg = colMasses![i],
                Vitality01 = colVitalities![i],
                LineageHash = unchecked((ulong)colLineages![i]),
                IsInTransit = 1,
            };
        }

        ulong tick = (ulong)_currentSimMicroTick;
        bool ok;
        CaravanSyncStatus status;
        lock (_coopAirshipAndGateLock)
        {
            ok = _portalCaravanSyncEngine.TryReceiveCaravan(in manifest, tick, out status);
            ProjectCoopAirshipAndGateSnapshotLocked(tick);
        }

        RpcId(senderPeerId, MethodName.AckCaravanManifestRpc, sequenceNumber, (int)status);

        _lastCaravanModalStatus = ok
            ? $"Received Seq #{sequenceNumber} (+{manifest.TotalMassKg:F1}kg, {status})"
            : $"Rejected Seq #{sequenceNumber} ({status})";
        RefreshModalPeersAndStatusOnly();
        _commandChat?.AddLogMessage(ok
            ? $"[color=#80cbc4]🌀 Portal Caravan Received:[/color] Seq #{sequenceNumber} from Peer #{senderPeerId} (+{manifest.TotalMassKg:F1}kg)."
            : $"[color=#ffb74d]🌀 Portal Caravan Rejected:[/color] Seq #{sequenceNumber} ({status}).");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void AckCaravanManifestRpc(ulong sequenceNumber, int statusCode)
    {
        CaravanSyncStatus status = Enum.IsDefined(typeof(CaravanSyncStatus), (byte)statusCode)
            ? (CaravanSyncStatus)statusCode
            : CaravanSyncStatus.RejectedHashMismatch;
        _lastCaravanModalStatus = $"Caravan Seq #{sequenceNumber} confirmed: {status}";
        RefreshModalPeersAndStatusOnly();
        _commandChat?.AddLogMessage($"[color=#80cbc4]🌀 Portal Caravan Ack:[/color] Seq #{sequenceNumber} -> {status}.");
    }

    private void BroadcastLocalHeroTransform()
    {
        if (Multiplayer == null || _enetPeer == null) return;

        Vector3 pos, vel;
        float yaw = _cameraController != null ? _cameraController.HeroYaw : 0.0f;
        float pitch = _cameraController != null ? _cameraController.HeroPitch : 0.0f;
        byte flags = 0;

        lock (_heroInputLock)
        {
            SVector3 p = _heroKinematicBody.Position;
            SVector3 v = _heroKinematicBody.Velocity;
            pos = new Vector3(p.X, p.Y, p.Z);
            vel = new Vector3(v.X, v.Y, v.Z);
            if (_heroKinematicBody.IsGrounded) flags |= (byte)RemotePlayerFlags.Grounded;
        }

        if (_isHeroMining) flags |= (byte)RemotePlayerFlags.Mining;
        if (_mountedSkyCreatureId >= 0) flags |= (byte)RemotePlayerFlags.Gliding;
        ushort heldMat = _creativeEquippedMaterial != MaterialId.None
            ? (ushort)_creativeEquippedMaterial
            : (ushort)Math.Clamp(_activeHotbarSlot, 0, ushort.MaxValue);

        if (Multiplayer.IsServer())
            Rpc(MethodName.SyncPlayerTransformRpc, pos, vel, yaw, pitch, heldMat, flags, (ulong)_currentSimMicroTick);
        else
            RpcId(1, MethodName.SyncPlayerTransformRpc, pos, vel, yaw, pitch, heldMat, flags, (ulong)_currentSimMicroTick);
    }

    private void ApplyRemoteVoxelEditOnWorker(in RemoteVoxelEditOp op)
    {
        if (_voxelWorld == null) return;

        if (op.IsCarve)
        {
            var existing = _voxelWorld.GetVoxel(op.VoxelX, op.VoxelY, op.VoxelZ);
            if (!existing.IsAir)
            {
                _voxelWorld.SetVoxel(op.VoxelX, op.VoxelY, op.VoxelZ, Chimera.Core.Voxels.Voxel.Air);
                _microBrickPool.RemoveBrick(op.VoxelX, op.VoxelY, op.VoxelZ);
                _detonateEngine.WakeDebrisNear(new SVector3(op.VoxelX + 0.5f, op.VoxelY + 0.5f, op.VoxelZ + 0.5f), 2.5f);
                DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, op.VoxelX, op.VoxelY, op.VoxelZ, _mpCaveInScratch.AsSpan());
                _needsRemesh = true;
            }
        }
        else
        {
            MaterialId mat = Enum.IsDefined(typeof(MaterialId), op.MaterialId) ? (MaterialId)op.MaterialId : MaterialId.RockGranite;
            if (mat != MaterialId.None && _voxelWorld.PlaceOrSealVoxel(op.VoxelX, op.VoxelY, op.VoxelZ, mat, out _, playerBuilt: true))
            {
                _detonateEngine.WakeDebrisNear(new SVector3(op.VoxelX + 0.5f, op.VoxelY + 0.5f, op.VoxelZ + 0.5f), 2.0f);
                _needsRemesh = true;
            }
        }
    }

    private void UpdateRemoteFriendAvatars(double delta)
    {
        MultiplayerPortalSnapshotFrame? frame = _multiplayerSnapshotBuffer?.Current;
        if (frame == null || !frame.Initialized) return;

        _staleAvatarPeerIdsScratch.Clear();
        foreach (var kvp in _remoteAvatarSlots)
        {
            bool stillConnected = false;
            for (int i = 0; i < frame.RemotePlayerCount; i++)
            {
                if (frame.RemotePlayers[i].IsConnected && frame.RemotePlayers[i].PeerId == kvp.Key) { stillConnected = true; break; }
            }
            if (!stillConnected) _staleAvatarPeerIdsScratch.Add(kvp.Key);
        }
        for (int i = 0; i < _staleAvatarPeerIdsScratch.Count; i++) HideRemoteAvatar(_staleAvatarPeerIdsScratch[i]);

        float dt = (float)delta;
        for (int i = 0; i < frame.RemotePlayerCount; i++)
        {
            ref readonly RemotePlayerState player = ref frame.RemotePlayers[i];
            if (!player.IsConnected || player.PeerId <= 0) continue;

            RemoteAvatarVisualSlot slot = GetOrCreateRemoteAvatarSlot(player.PeerId);
            float horizSpeed = MathF.Sqrt((player.Velocity.X * player.Velocity.X) + (player.Velocity.Z * player.Velocity.Z));
            slot.WalkPhase = (slot.WalkPhase + horizSpeed * dt * 4.2f) % MathF.Tau;
            float legSwing = horizSpeed > 0.15f ? MathF.Sin(slot.WalkPhase) * (MathF.PI / 6.0f) : 0.0f;
            bool isMining = (player.Flags & (byte)RemotePlayerFlags.Mining) != 0;
            float armSwing = isMining ? -0.95f + MathF.Sin((float)Time.GetTicksMsec() * 0.014f) * 0.55f : -legSwing;

            uint colorHash = (uint)(player.FriendId ^ (ulong)player.PeerId);
            float r = 0.25f + ((colorHash & 0xFFu) / 255.0f) * 0.65f;
            float g = 0.30f + (((colorHash >> 8) & 0xFFu) / 255.0f) * 0.60f;
            float b = 0.35f + (((colorHash >> 16) & 0xFFu) / 255.0f) * 0.60f;

            var pawnState = new PawnRenderState(
                EntityId: (ulong)(800000 + player.PeerId),
                Position: player.Position,
                RotationEuler: new SVector3(0.0f, player.Yaw, 0.0f),
                Scale: new SVector3(1.0f, 1.0f, 1.0f),
                BaseColor: new SVector4(r, g, b, 1.0f),
                BioluminescenceIntensity: 0.0f,
                StressLevel: 0.0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: legSwing,
                ArmSwingAngleRad: armSwing,
                IsHumanoid: true,
                SpeciesId: 0);

            slot.Rig.Visible = true;
            slot.Rig.UpdateFromRenderState(in pawnState);

            string friendName = ResolvePeerDisplayName(player.PeerId, player.FriendId);
            if (!string.Equals(slot.LastLabelText, friendName, StringComparison.Ordinal))
            {
                slot.LastLabelText = friendName;
                slot.Nametag.Text = friendName;
            }
        }
    }

    private RemoteAvatarVisualSlot GetOrCreateRemoteAvatarSlot(int peerId)
    {
        if (_remoteAvatarSlots.TryGetValue(peerId, out RemoteAvatarVisualSlot? existing)) return existing;

        var rig = new HumanoidVoxelRigNode { Name = $"RemoteFriendRig_{peerId}" };
        var nametag = new Label3D
        {
            Name = $"RemoteFriendNametag_{peerId}",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 40,
            PixelSize = 0.006f,
            OutlineSize = 8,
            NoDepthTest = false,
            Position = new Vector3(0.0f, 2.25f, 0.0f),
            Modulate = new Color(0.45f, 0.92f, 1.0f)
        };
        rig.AddChild(nametag);
        AddChild(rig);

        var created = new RemoteAvatarVisualSlot { PeerId = peerId, Rig = rig, Nametag = nametag };
        _remoteAvatarSlots[peerId] = created;
        return created;
    }

    private void HideRemoteAvatar(int peerId)
    {
        if (_remoteAvatarSlots.TryGetValue(peerId, out RemoteAvatarVisualSlot? slot) && IsInstanceValid(slot.Rig)) slot.Rig.Visible = false;
    }

    private void ClearAllRemoteAvatars()
    {
        foreach (var kvp in _remoteAvatarSlots)
        {
            if (IsInstanceValid(kvp.Value.Rig)) kvp.Value.Rig.Visible = false;
        }
    }

    private void PublishMultiplayerSnapshot()
    {
        _multiplayerSnapshotBufIdx ^= 1;
        MultiplayerPortalSnapshotFrame frame = _multiplayerSnapshotFrames[_multiplayerSnapshotBufIdx];
        frame.Telemetry = _multiplayerSession.CaptureSnapshot();
        ReadOnlySpan<RemotePlayerState> players = _multiplayerSession.RemotePlayers;
        int count = Math.Min(players.Length, frame.RemotePlayers.Length);
        players[..count].CopyTo(frame.RemotePlayers);
        frame.RemotePlayerCount = count;
        frame.Initialized = true;
        _multiplayerSnapshotBuffer?.Publish(frame);
    }

    private void EnsureHostedPortalPublishedOnWorker()
    {
        _pendingHostPortalPublishVerify = false;
        Span<AlienPhysicsPortal> scratch = stackalloc AlienPhysicsPortal[AlienPhysicsPortalHubEngine.MaxPortals];
        int count = _alienPortalHubEngine.CopyActivePortals(scratch);
        for (int i = count - 1; i >= 0; i--)
        {
            if (scratch[i].AuthorEntityId == LocalHeroPlayerId && !scratch[i].IsPublished)
            {
                string slug = string.IsNullOrWhiteSpace(_pendingHostPortalTitle) ? "chimera-portal" : _pendingHostPortalTitle.ToLowerInvariant().Replace(' ', '-');
                _alienPortalHubEngine.PublishPortal(scratch[i].PortalId, _pendingHostVisibility, new FixedString64(slug));
                break;
            }
        }
    }

    private uint PredictNextWorldPortalId()
    {
        uint maxId = 0u;
        PortalsAndGuildSnapshotFrame? pSnap = _portalsAndGuildSnapshotBuffer?.Current;
        if (pSnap != null && pSnap.Initialized)
        {
            for (int i = 0; i < pSnap.PortalCount; i++)
            {
                if (pSnap.Portals[i].PortalId > maxId) maxId = pSnap.Portals[i].PortalId;
            }
        }
        return maxId + 1u;
    }

    private ulong ResolveIncomingFriendIdLocked(ulong peerFriendId, string friendCode)
    {
        if (peerFriendId != 0UL && _multiplayerSession.TryGetFriend(peerFriendId, out _)) return peerFriendId;
        if (!string.IsNullOrWhiteSpace(friendCode))
        {
            ulong codeHash = PortalMultiplayerSessionEngine.HashFriendCode(friendCode.AsSpan());
            ReadOnlySpan<FriendRecord> friends = _multiplayerSession.Friends;
            for (int i = 0; i < friends.Length; i++)
            {
                if (friends[i].FriendCodeHash == codeHash) return friends[i].FriendId;
            }
        }
        return peerFriendId;
    }

    private string ResolvePeerDisplayName(int peerId, ulong friendId)
    {
        lock (_multiplayerSessionLock) { return ResolvePeerDisplayNameNoLock(peerId, friendId); }
    }

    private ulong ResolveFriendIdArg(string token)
    {
        if (ulong.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong numericId)) return numericId;
        if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && ulong.TryParse(token[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong hexId)) return hexId;
        lock (_multiplayerSessionLock)
        {
            ReadOnlySpan<FriendRecord> friends = _multiplayerSession.Friends;
            for (int i = 0; i < friends.Length; i++)
            {
                if (friends[i].DisplayName.ToString().Equals(token, StringComparison.OrdinalIgnoreCase)) return friends[i].FriendId;
            }
        }
        return 0UL;
    }

    private void ProcessPendingDeniedPeerDisconnects(double delta)
    {
        for (int i = _pendingDeniedPeerDisconnects.Count - 1; i >= 0; i--)
        {
            var entry = _pendingDeniedPeerDisconnects[i];
            double rem = entry.RemainingSeconds - delta;
            if (rem <= 0.0)
            {
                _pendingDeniedPeerDisconnects.RemoveAt(i);
                if (_enetPeer != null && Multiplayer != null && Multiplayer.IsServer())
                {
                    try { _enetPeer.DisconnectPeer(entry.PeerId); } catch { }
                }
            }
            else _pendingDeniedPeerDisconnects[i] = (entry.PeerId, rem);
        }
    }

    private void LoadFriendsRosterFromDisk()
    {
        if (!global::Godot.FileAccess.FileExists(FriendsJsonPath)) return;
        try
        {
            using var file = global::Godot.FileAccess.Open(FriendsJsonPath, global::Godot.FileAccess.ModeFlags.Read);
            if (file == null) return;
            string json = file.GetAsText();
            if (string.IsNullOrWhiteSpace(json)) return;
            var doc = JsonSerializer.Deserialize<FriendPersistenceDocument>(json);
            if (doc == null) return;
            if (doc.LocalFriendId != 0UL) _localFriendId = doc.LocalFriendId;

            lock (_multiplayerSessionLock)
            {
                for (int i = 0; i < doc.Friends.Count; i++)
                {
                    FriendPersistenceItem item = doc.Friends[i];
                    if (string.IsNullOrWhiteSpace(item.FriendCode)) continue;
                    if (_multiplayerSession.TryAddFriend(item.DisplayName, item.FriendCode, item.EndpointIp, item.Port, out ulong fid))
                    {
                        _friendCodeById[fid] = item.FriendCode;
                        if (item.IsAccepted) _multiplayerSession.TryAcceptFriend(fid);
                        if (item.LinkedPortalId != 0UL) _multiplayerSession.TryUpdateFriendPresence(fid, false, item.LinkedPortalId);
                    }
                }
            }
        }
        catch (Exception ex) { GD.PrintErr($"[MultiplayerPortal] Failed loading {FriendsJsonPath}: {ex.Message}"); }
    }

    private void SaveFriendsRosterToDisk()
    {
        try
        {
            var doc = new FriendPersistenceDocument { LocalFriendId = _localFriendId };
            lock (_multiplayerSessionLock)
            {
                ReadOnlySpan<FriendRecord> friends = _multiplayerSession.Friends;
                for (int i = 0; i < friends.Length; i++)
                {
                    ref readonly FriendRecord rec = ref friends[i];
                    string code = _friendCodeById.TryGetValue(rec.FriendId, out string? savedCode) ? savedCode : $"HASH-{rec.FriendCodeHash:X12}";
                    doc.Friends.Add(new FriendPersistenceItem
                    {
                        DisplayName = rec.DisplayName.ToString(), FriendCode = code,
                        EndpointIp = FormatIpv4(rec.EndpointIpv4), Port = rec.Port,
                        LinkedPortalId = rec.LinkedPortalId, IsAccepted = rec.IsAccepted
                    });
                }
            }
            string json = JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true });
            using var file = global::Godot.FileAccess.Open(FriendsJsonPath, global::Godot.FileAccess.ModeFlags.Write);
            file?.StoreString(json);
        }
        catch (Exception ex) { GD.PrintErr($"[MultiplayerPortal] Failed saving {FriendsJsonPath}: {ex.Message}"); }
    }

    private void RefreshModalRosterAndStatus(string? overrideStatus = null)
    {
        if (_multiplayerPortalModal == null) return;
        _multiplayerPortalModal.SetLocalIdentity(_localFriendId, _localFriendCode);
        _modalFriendsScratch.Clear();
        lock (_multiplayerSessionLock)
        {
            ReadOnlySpan<FriendRecord> friends = _multiplayerSession.Friends;
            for (int i = 0; i < friends.Length; i++)
            {
                ref readonly FriendRecord f = ref friends[i];
                string code = _friendCodeById.TryGetValue(f.FriendId, out string? c) ? c : $"HASH-{f.FriendCodeHash:X12}";
                _modalFriendsScratch.Add(new FriendRosterViewEntry(f.FriendId, f.DisplayName.ToString(), code, FormatIpv4(f.EndpointIpv4), f.Port, f.LinkedPortalId, f.IsAccepted, f.IsOnline));
            }
        }
        _multiplayerPortalModal.SetFriends(_modalFriendsScratch);
        RefreshModalPeersAndStatusOnly(overrideStatus);
    }

    private void RefreshModalPeersAndStatusOnly(string? overrideStatus = null)
    {
        if (_multiplayerPortalModal == null) return;
        _modalPeersScratch.Clear();
        MultiplayerSessionRole role;
        HostedPortalSession session;

        lock (_multiplayerSessionLock)
        {
            role = _multiplayerSession.Role;
            session = _multiplayerSession.CurrentSession;
            ReadOnlySpan<RemotePlayerState> players = _multiplayerSession.RemotePlayers;
            for (int i = 0; i < players.Length; i++)
            {
                ref readonly RemotePlayerState p = ref players[i];
                if (!p.IsConnected) continue;
                _modalPeersScratch.Add(new ConnectedPeerViewEntry(p.PeerId, p.FriendId, ResolvePeerDisplayNameNoLock(p.PeerId, p.FriendId), new Vector3(p.Position.X, p.Position.Y, p.Position.Z), p.LastTick));
            }
        }
        _multiplayerPortalModal.SetConnectedPeers(_modalPeersScratch);

        string status = !string.IsNullOrWhiteSpace(overrideStatus) ? overrideStatus : role switch
        {
            MultiplayerSessionRole.Host => $"Status: Hosting Portal #{session.PortalId} on UDP :{session.Port} ({session.Visibility}, {session.ConnectedCount}/{session.MaxPlayers} players)",
            MultiplayerSessionRole.Client when _joinAuthorized => $"Status: Connected to Portal #{session.PortalId} ({session.ConnectedCount} active players)",
            MultiplayerSessionRole.Client when _joinAuthorizationPending => $"Status: Authorizing Portal #{_pendingJoinPortalId}...",
            _ => "Status: Offline (Not hosting or connected)"
        };
        _multiplayerPortalModal.SetSessionStatus(status, role == MultiplayerSessionRole.Host, role == MultiplayerSessionRole.Client);

        PortalCaravanSyncSnapshot caravanSnap = LatestCoopAirshipAndGateSnapshot?.CaravanSync ?? default;
        bool canSendCaravan = (role == MultiplayerSessionRole.Host || (role == MultiplayerSessionRole.Client && _joinAuthorized))
            && _peerCaravanSeedByPeerId.Count > 0;
        string caravanText = string.IsNullOrWhiteSpace(_lastCaravanModalStatus)
            ? $"Ledger: {caravanSnap.TotalLocalMassKg:F0}kg local ({caravanSnap.LocalGoodSlotCount} goods) | Settled: {caravanSnap.SettledInboundCount} | Peers: {_peerCaravanSeedByPeerId.Count}"
            : $"{_lastCaravanModalStatus} | Local: {caravanSnap.TotalLocalMassKg:F0}kg (Settled: {caravanSnap.SettledInboundCount})";
        _multiplayerPortalModal.SetCaravanStatus(caravanText, canSendCaravan);
    }

    private void SetModalStatus(string text, bool isHosting, bool isClientConnected) => _multiplayerPortalModal?.SetSessionStatus(text, isHosting, isClientConnected);

    private string ResolvePeerDisplayNameNoLock(int peerId, ulong friendId)
    {
        if (friendId != 0UL && _multiplayerSession.TryGetFriend(friendId, out FriendRecord rec))
        {
            string n = rec.DisplayName.ToString();
            if (!string.IsNullOrWhiteSpace(n)) return n;
        }
        return peerId == 1 ? "Portal Host" : $"Friend #{peerId}";
    }

    private void LogFriendsRosterToChat()
    {
        lock (_multiplayerSessionLock)
        {
            ReadOnlySpan<FriendRecord> friends = _multiplayerSession.Friends;
            if (friends.Length == 0)
            {
                _commandChat?.AddLogMessage($"[color=#4fc3f7]👥 Friends (0):[/color] Your Code is [b]{_localFriendCode}[/b]. Use /addfriend <name> <code_or_id> <ip:port> or /multiplayer.");
                return;
            }
            _commandChat?.AddLogMessage($"[color=#4fc3f7]👥 Friends ({friends.Length}):[/color] Your Code: [b]{_localFriendCode}[/b]");
            for (int i = 0; i < friends.Length; i++)
            {
                ref readonly FriendRecord f = ref friends[i];
                string code = _friendCodeById.TryGetValue(f.FriendId, out string? c) ? c : $"HASH-{f.FriendCodeHash:X12}";
                string status = f.IsAccepted ? (f.IsOnline ? "Accepted/Online" : "Accepted") : "Pending";
                _commandChat?.AddLogMessage($"  • {f.DisplayName} | {code} | {FormatIpv4(f.EndpointIpv4)}:{f.Port} | {status} (ID 0x{f.FriendId:X16})");
            }
        }
    }

    private static string FormatIpv4(uint packed) => packed == 0u ? "0.0.0.0" : $"{(packed >> 24) & 0xFFu}.{(packed >> 16) & 0xFFu}.{(packed >> 8) & 0xFFu}.{packed & 0xFFu}";

    private static ulong Mix64Mp(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
