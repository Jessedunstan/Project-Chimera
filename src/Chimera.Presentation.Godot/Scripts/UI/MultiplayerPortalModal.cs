using System;
using System.Collections.Generic;
using System.Globalization;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Portals;
using Godot;

namespace Chimera.Presentation.Godot.UI;

/// <summary>View-model entry for a persistent friend roster item in <see cref="MultiplayerPortalModal"/>.</summary>
public readonly record struct FriendRosterViewEntry(
    ulong FriendId,
    string DisplayName,
    string FriendCode,
    string EndpointIp,
    ushort Port,
    ulong LinkedPortalId,
    bool IsAccepted,
    bool IsOnline);

/// <summary>View-model entry for a live connected ENet peer in <see cref="MultiplayerPortalModal"/>.</summary>
public readonly record struct ConnectedPeerViewEntry(
    int PeerId,
    ulong FriendId,
    string DisplayName,
    Vector3 Position,
    ulong LastTick);

/// <summary>
/// Centered, dark translucent Godot <see cref="PanelContainer"/> modal for ENet multiplayer portal hosting,
/// direct/friend joining, friend code sharing, and persistent friend roster management.
/// </summary>
public partial class MultiplayerPortalModal : PanelContainer
{
    private Label _identityLabel = null!;
    private Button _copyCodeButton = null!;
    private LineEdit _portalTitleEdit = null!;
    private SpinBox _hostPortSpin = null!;
    private OptionButton _visibilityOption = null!;
    private SpinBox _maxPlayersSpin = null!;
    private Button _hostButton = null!;
    private Button _stopHostButton = null!;
    private Label _statusLabel = null!;

    private LineEdit _friendNameEdit = null!;
    private LineEdit _friendCodeEdit = null!;
    private LineEdit _friendEndpointEdit = null!;
    private VBoxContainer _friendsListBox = null!;

    private LineEdit _directEndpointEdit = null!;
    private LineEdit _directPortalIdEdit = null!;
    private Button _joinButton = null!;
    private Button _disconnectButton = null!;
    private VBoxContainer _peersListBox = null!;

    private OptionButton _caravanMaterialOption = null!;
    private SpinBox _caravanQtySpin = null!;
    private Button _sendCaravanButton = null!;
    private Label _caravanStatusLabel = null!;

    private string _localFriendCode = "CHM-0000-0000-0000";
    private bool _isOpen;

    public bool IsOpen => _isOpen;

    public event Action<string, ushort, PortalVisibilityScope, int>? OnHostPortalRequested;
    public event Action? OnStopHostingRequested;
    public event Action<string, string, string, ushort>? OnAddFriendRequested;
    public event Action<ulong>? OnAcceptFriendRequested;
    public event Action<ulong>? OnRemoveFriendRequested;
    public event Action<string, ushort, ulong>? OnJoinPortalRequested;
    public event Action? OnDisconnectRequested;
    public event Action<MaterialId, int>? OnSendCaravanRequested;
    public event Action<bool>? OnModalToggled;

    public override void _Ready()
    {
        Name = "MultiplayerPortalModal";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;

        AnchorLeft = 0.5f;
        AnchorRight = 0.5f;
        AnchorTop = 0.5f;
        AnchorBottom = 0.5f;
        OffsetLeft = -460f;
        OffsetRight = 460f;
        OffsetTop = -370f;
        OffsetBottom = 370f;
        CustomMinimumSize = new Vector2(920f, 740f);

        AddThemeStyleboxOverride("panel", CreateBoxStyle(new Color(0.06f, 0.09f, 0.15f, 0.96f), new Color(0.18f, 0.70f, 0.95f, 0.90f), 2, 10, 18, 14));

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        AddChild(root);

        BuildTopBar(root);
        BuildHostSection(root);
        BuildFriendsSection(root);
        BuildDirectJoinAndPeersSection(root);
        BuildCaravanSyncSection(root);
    }

    public override void _Input(InputEvent @event)
    {
        if (_isOpen && @event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    public void Open()
    {
        _isOpen = true;
        Visible = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        OnModalToggled?.Invoke(true);
    }

    public void Close()
    {
        _isOpen = false;
        Visible = false;
        OnModalToggled?.Invoke(false);
    }

    public void Toggle()
    {
        if (_isOpen) Close();
        else Open();
    }

    public void SetLocalIdentity(ulong friendId, string friendCode)
    {
        _localFriendCode = string.IsNullOrWhiteSpace(friendCode) ? "CHM-0000-0000-0000" : friendCode;
        if (_identityLabel != null)
        {
            _identityLabel.Text = $"Friend ID: 0x{friendId:X16}  |  Code: {_localFriendCode}";
        }
    }

    public void SetSessionStatus(string statusText, bool isHosting, bool isClientConnected)
    {
        if (_statusLabel != null)
        {
            _statusLabel.Text = statusText;
            _statusLabel.AddThemeColorOverride("font_color", isHosting
                ? new Color(0.45f, 0.95f, 0.65f)
                : (isClientConnected ? new Color(0.35f, 0.85f, 1.0f) : new Color(0.76f, 0.84f, 0.94f)));
        }

        if (_hostButton != null) _hostButton.Disabled = isHosting || isClientConnected;
        if (_stopHostButton != null) _stopHostButton.Disabled = !isHosting;
        if (_joinButton != null) _joinButton.Disabled = isHosting || isClientConnected;
        if (_disconnectButton != null) _disconnectButton.Disabled = !isHosting && !isClientConnected;
        if (_sendCaravanButton != null) _sendCaravanButton.Disabled = !isHosting && !isClientConnected;
    }

    public void SetCaravanStatus(string statusText, bool canSend)
    {
        if (_caravanStatusLabel != null)
        {
            _caravanStatusLabel.Text = statusText;
        }
        if (_sendCaravanButton != null)
        {
            _sendCaravanButton.Disabled = !canSend;
        }
    }

    public void SetFriends(IReadOnlyList<FriendRosterViewEntry> friends)
    {
        if (_friendsListBox == null) return;
        ClearChildren(_friendsListBox);

        if (friends.Count == 0)
        {
            _friendsListBox.AddChild(MakeLabel("No friends added yet. Share your Friend Code above or add a friend by Name, Code, and IP:Port.", 12, new Color(0.65f, 0.72f, 0.82f)));
            return;
        }

        for (int i = 0; i < friends.Count; i++)
        {
            _friendsListBox.AddChild(BuildFriendRow(friends[i]));
        }
    }

    public void SetConnectedPeers(IReadOnlyList<ConnectedPeerViewEntry> peers)
    {
        if (_peersListBox == null) return;
        ClearChildren(_peersListBox);

        if (peers.Count == 0)
        {
            _peersListBox.AddChild(MakeLabel("No remote peers connected.", 12, new Color(0.62f, 0.70f, 0.80f)));
            return;
        }

        for (int i = 0; i < peers.Count; i++)
        {
            ConnectedPeerViewEntry p = peers[i];
            _peersListBox.AddChild(MakeLabel(
                $"Peer #{p.PeerId}  |  {p.DisplayName} (0x{p.FriendId:X8})  |  XYZ ({p.Position.X:F1}, {p.Position.Y:F1}, {p.Position.Z:F1})  |  Tick {p.LastTick}",
                12,
                new Color(0.75f, 0.92f, 1.0f)));
        }
    }

    private void BuildTopBar(VBoxContainer root)
    {
        var topRow = MakeHBox(8, root);
        var title = MakeLabel("Multiplayer Portals & Friends", 18, new Color(0.24f, 0.86f, 1.0f));
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        topRow.AddChild(title);

        _identityLabel = MakeLabel($"Friend ID: 0x0  |  Code: {_localFriendCode}", 12, new Color(0.95f, 0.86f, 0.42f));
        topRow.AddChild(_identityLabel);

        _copyCodeButton = MakeButton("Copy Code", 12, () =>
        {
            DisplayServer.ClipboardSet(_localFriendCode);
            _copyCodeButton.Text = "Copied!";
        });
        topRow.AddChild(_copyCodeButton);
        topRow.AddChild(MakeButton("[X] Close", 12, Close));
    }

    private void BuildHostSection(VBoxContainer root)
    {
        var panel = CreateSectionPanel("HOST PORTAL", out var box);
        root.AddChild(panel);

        var row = MakeHBox(8, box);
        _portalTitleEdit = MakeLineEdit("Chimera Colony Portal", "Portal Title", 0, expand: true);
        row.AddChild(_portalTitleEdit);

        row.AddChild(MakeLabel("Port:", 12, null));
        _hostPortSpin = new SpinBox { MinValue = 1024, MaxValue = 65535, Step = 1, Value = 7777, CustomMinimumSize = new Vector2(88, 0) };
        row.AddChild(_hostPortSpin);

        row.AddChild(MakeLabel("Visibility:", 12, null));
        _visibilityOption = new OptionButton { CustomMinimumSize = new Vector2(130, 0) };
        _visibilityOption.AddItem("FriendsOnly", (int)PortalVisibilityScope.FriendsOnly);
        _visibilityOption.AddItem("PublicServer", (int)PortalVisibilityScope.PublicServer);
        _visibilityOption.Selected = 1;
        row.AddChild(_visibilityOption);

        row.AddChild(MakeLabel("Max:", 12, null));
        _maxPlayersSpin = new SpinBox { MinValue = 2, MaxValue = 16, Step = 1, Value = 8, CustomMinimumSize = new Vector2(68, 0) };
        row.AddChild(_maxPlayersSpin);

        _hostButton = MakeButton("Create & Host Portal", 12, EmitHostRequested);
        row.AddChild(_hostButton);

        _stopHostButton = MakeButton("Stop Hosting", 12, () => OnStopHostingRequested?.Invoke());
        _stopHostButton.Disabled = true;
        row.AddChild(_stopHostButton);

        _statusLabel = MakeLabel("Status: Offline (Not hosting or connected)", 12, new Color(0.76f, 0.84f, 0.94f));
        box.AddChild(_statusLabel);
    }

    private void BuildFriendsSection(VBoxContainer root)
    {
        var panel = CreateSectionPanel("FRIENDS ROSTER", out var box);
        panel.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(panel);

        var addRow = MakeHBox(6, box);
        _friendNameEdit = MakeLineEdit(string.Empty, "Friend Name", 150, expand: false);
        _friendCodeEdit = MakeLineEdit(string.Empty, "Friend Code (CHM-XXXX-XXXX-XXXX)", 0, expand: true);
        _friendEndpointEdit = MakeLineEdit("127.0.0.1:7777", "IP:Port (e.g. 127.0.0.1:7777)", 190, expand: false);
        addRow.AddChild(_friendNameEdit);
        addRow.AddChild(_friendCodeEdit);
        addRow.AddChild(_friendEndpointEdit);
        addRow.AddChild(MakeButton("Add Friend", 12, EmitAddFriendRequested));

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 175),
            HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever
        };
        box.AddChild(scroll);

        _friendsListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _friendsListBox.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_friendsListBox);
    }

    private void BuildDirectJoinAndPeersSection(VBoxContainer root)
    {
        var panel = CreateSectionPanel("DIRECT JOIN & CONNECTED PEERS", out var box);
        root.AddChild(panel);

        var joinRow = MakeHBox(8, box);
        joinRow.AddChild(MakeLabel("IP:Port:", 12, null));
        _directEndpointEdit = MakeLineEdit("127.0.0.1:7777", "127.0.0.1:7777", 0, expand: true);
        joinRow.AddChild(_directEndpointEdit);

        joinRow.AddChild(MakeLabel("Portal ID:", 12, null));
        _directPortalIdEdit = MakeLineEdit("1", "Portal ID", 120, expand: false);
        joinRow.AddChild(_directPortalIdEdit);

        _joinButton = MakeButton("Join Portal", 12, EmitDirectJoinRequested);
        joinRow.AddChild(_joinButton);

        _disconnectButton = MakeButton("Disconnect", 12, () => OnDisconnectRequested?.Invoke());
        _disconnectButton.Disabled = true;
        joinRow.AddChild(_disconnectButton);

        var peersScroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 88), HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever };
        box.AddChild(peersScroll);

        _peersListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _peersListBox.AddThemeConstantOverride("separation", 3);
        peersScroll.AddChild(_peersListBox);
    }

    private void BuildCaravanSyncSection(VBoxContainer root)
    {
        var panel = CreateSectionPanel("PORTAL CARAVAN SYNC", out var box);
        root.AddChild(panel);

        var row = MakeHBox(8, box);
        row.AddChild(MakeLabel("Commodity:", 12, null));
        _caravanMaterialOption = new OptionButton { CustomMinimumSize = new Vector2(150, 0) };
        _caravanMaterialOption.AddItem("Iron Ingots", (int)MaterialId.MetalIron);
        _caravanMaterialOption.AddItem("Steel Ingots", (int)MaterialId.MetalSteel);
        _caravanMaterialOption.AddItem("Oak Timber", (int)MaterialId.WoodOak);
        _caravanMaterialOption.Selected = 0;
        row.AddChild(_caravanMaterialOption);

        row.AddChild(MakeLabel("Qty:", 12, null));
        _caravanQtySpin = new SpinBox
        {
            MinValue = 1,
            MaxValue = 64,
            Step = 1,
            Value = 4,
            CustomMinimumSize = new Vector2(72, 0)
        };
        row.AddChild(_caravanQtySpin);

        _sendCaravanButton = MakeButton("Send Caravan via Portal", 12, EmitSendCaravanRequested);
        _sendCaravanButton.Disabled = true;
        row.AddChild(_sendCaravanButton);

        _caravanStatusLabel = MakeLabel("Caravan Ledger: Connect to a peer to dispatch cross-world caravans.", 11, new Color(0.76f, 0.88f, 0.96f));
        _caravanStatusLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(_caravanStatusLabel);
    }

    private void EmitSendCaravanRequested()
    {
        int selectedId = _caravanMaterialOption.GetSelectedId();
        MaterialId mat = Enum.IsDefined(typeof(MaterialId), (ushort)selectedId)
            ? (MaterialId)selectedId
            : MaterialId.MetalIron;
        int qty = Math.Clamp((int)_caravanQtySpin.Value, 1, 64);
        OnSendCaravanRequested?.Invoke(mat, qty);
    }

    private Control BuildFriendRow(FriendRosterViewEntry friend)
    {
        var rowPanel = new PanelContainer();
        rowPanel.AddThemeStyleboxOverride("panel", CreateBoxStyle(new Color(0.10f, 0.14f, 0.22f, 0.90f), new Color(0.18f, 0.45f, 0.72f, 0.45f), 0, 4, 8, 4));

        var row = MakeHBox(8, rowPanel);
        string name = string.IsNullOrWhiteSpace(friend.DisplayName) ? $"Friend 0x{friend.FriendId:X8}" : friend.DisplayName;
        var nameLbl = MakeLabel(name, 12, new Color(0.95f, 0.95f, 0.98f), 130);
        var codeLbl = MakeLabel(friend.FriendCode, 11, new Color(0.75f, 0.85f, 0.95f), 165);
        var epLbl = MakeLabel($"{friend.EndpointIp}:{friend.Port}", 11, new Color(0.65f, 0.78f, 0.90f));
        epLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        string statusStr = friend.IsAccepted ? (friend.IsOnline ? "Accepted • Online" : "Accepted") : "Pending";
        var statusLbl = MakeLabel(statusStr, 11, friend.IsAccepted ? new Color(0.45f, 0.92f, 0.62f) : new Color(1.0f, 0.78f, 0.35f), 115);

        row.AddChild(nameLbl);
        row.AddChild(codeLbl);
        row.AddChild(epLbl);
        row.AddChild(statusLbl);

        ulong fid = friend.FriendId;
        if (!friend.IsAccepted)
        {
            row.AddChild(MakeButton("Accept", 11, () => OnAcceptFriendRequested?.Invoke(fid)));
        }

        var joinBtn = MakeButton("Join Portal", 11, () =>
        {
            ulong portalId = friend.LinkedPortalId != 0UL ? friend.LinkedPortalId : 1UL;
            OnJoinPortalRequested?.Invoke(friend.EndpointIp, friend.Port, portalId);
        });
        joinBtn.Disabled = !friend.IsAccepted;
        row.AddChild(joinBtn);
        row.AddChild(MakeButton("Remove", 11, () => OnRemoveFriendRequested?.Invoke(fid)));
        return rowPanel;
    }

    private void EmitHostRequested()
    {
        string title = string.IsNullOrWhiteSpace(_portalTitleEdit.Text) ? "Chimera Portal" : _portalTitleEdit.Text.Trim();
        ushort port = (ushort)Math.Clamp((int)_hostPortSpin.Value, 1024, 65535);
        var scope = _visibilityOption.GetSelectedId() == (int)PortalVisibilityScope.FriendsOnly
            ? PortalVisibilityScope.FriendsOnly
            : PortalVisibilityScope.PublicServer;
        int maxPlayers = Math.Clamp((int)_maxPlayersSpin.Value, 2, 16);
        OnHostPortalRequested?.Invoke(title, port, scope, maxPlayers);
    }

    private void EmitAddFriendRequested()
    {
        string name = string.IsNullOrWhiteSpace(_friendNameEdit.Text) ? "Friend" : _friendNameEdit.Text.Trim();
        string code = _friendCodeEdit.Text.Trim();
        if (!TryParseEndpoint(_friendEndpointEdit.Text, 7777, out string ip, out ushort port))
        {
            ip = "127.0.0.1";
            port = 7777;
        }
        OnAddFriendRequested?.Invoke(name, code, ip, port);
    }

    private void EmitDirectJoinRequested()
    {
        if (!TryParseEndpoint(_directEndpointEdit.Text, 7777, out string ip, out ushort port))
        {
            SetSessionStatus("Status: Invalid IP:Port endpoint.", false, false);
            return;
        }

        ulong portalId = ulong.TryParse(_directPortalIdEdit.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsedId) && parsedId > 0UL
            ? parsedId
            : 1UL;
        OnJoinPortalRequested?.Invoke(ip, port, portalId);
    }

    public static bool TryParseEndpoint(string? text, ushort defaultPort, out string ip, out ushort port)
    {
        ip = "127.0.0.1";
        port = defaultPort;
        if (string.IsNullOrWhiteSpace(text)) return false;

        string trimmed = text.Trim();
        int colonIdx = trimmed.LastIndexOf(':');
        if (colonIdx > 0 && colonIdx < trimmed.Length - 1)
        {
            ip = trimmed[..colonIdx].Trim();
            if (!ushort.TryParse(trimmed[(colonIdx + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out port) || port == 0)
            {
                return false;
            }
        }
        else
        {
            ip = trimmed;
        }

        if (ip.Equals("localhost", StringComparison.OrdinalIgnoreCase)) ip = "127.0.0.1";
        return !string.IsNullOrWhiteSpace(ip);
    }

    private static PanelContainer CreateSectionPanel(string header, out VBoxContainer inner)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", CreateBoxStyle(new Color(0.08f, 0.11f, 0.18f, 0.92f), new Color(0.20f, 0.56f, 0.84f, 0.60f), 1, 6, 10, 8));
        inner = new VBoxContainer();
        inner.AddThemeConstantOverride("separation", 6);
        panel.AddChild(inner);
        inner.AddChild(MakeLabel(header, 11, new Color(0.32f, 0.82f, 0.98f)));
        return panel;
    }

    private static StyleBoxFlat CreateBoxStyle(Color bg, Color border, int borderW, int radius, int marginH, int marginV) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthBottom = borderW,
        BorderWidthLeft = borderW,
        BorderWidthRight = borderW,
        BorderWidthTop = borderW,
        CornerRadiusBottomLeft = radius,
        CornerRadiusBottomRight = radius,
        CornerRadiusTopLeft = radius,
        CornerRadiusTopRight = radius,
        ContentMarginLeft = marginH,
        ContentMarginRight = marginH,
        ContentMarginTop = marginV,
        ContentMarginBottom = marginV
    };

    private static HBoxContainer MakeHBox(int sep, Node parent)
    {
        var h = new HBoxContainer();
        h.AddThemeConstantOverride("separation", sep);
        parent.AddChild(h);
        return h;
    }

    private static Label MakeLabel(string text, int fontSize, Color? color, float minW = 0f)
    {
        var lbl = new Label { Text = text };
        if (minW > 0f) lbl.CustomMinimumSize = new Vector2(minW, 0f);
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        if (color.HasValue) lbl.AddThemeColorOverride("font_color", color.Value);
        return lbl;
    }

    private static LineEdit MakeLineEdit(string text, string placeholder, float minW, bool expand)
    {
        var edit = new LineEdit { Text = text, PlaceholderText = placeholder };
        if (minW > 0f) edit.CustomMinimumSize = new Vector2(minW, 0f);
        if (expand) edit.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        edit.AddThemeFontSizeOverride("font_size", 12);
        return edit;
    }

    private static Button MakeButton(string text, int fontSize, Action onPressed)
    {
        var btn = new Button { Text = text };
        btn.AddThemeFontSizeOverride("font_size", fontSize);
        btn.Pressed += onPressed;
        return btn;
    }

    private static void ClearChildren(Node container)
    {
        foreach (Node child in container.GetChildren()) child.QueueFree();
    }
}
