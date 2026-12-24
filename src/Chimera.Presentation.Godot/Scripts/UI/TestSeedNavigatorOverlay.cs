using System;
using Chimera.Core.Physics;
using Chimera.Presentation.Godot.World;
using Godot;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Clean, Zero-Overlap VBoxContainer UI Suite for PROJECT GOD Test Seed Sites on TEST SEED 3249654f4f44954:
/// 1. Compact Site Telemetry Card (hidden until visiting a PROJECT GOD site or toggled via /sites hud).
/// 2. [F6] Project God Test Site Teleport Navigator Modal (click any non-overlapping TEST SEED site to teleport).
/// 3. Integrated Command Chat Bar supporting `/test &lt;id&gt;`, `/sites`, `/follow_bot`, `/erupt`, `/snowman_test`, `/chop`.
/// Bound to [F6] to avoid conflicting with Chimera's [F4] ScenarioNavigatorModal.
/// </summary>
public sealed partial class TestSeedNavigatorOverlay : CanvasLayer
{
    public event Action<string>? OnTeleportRequested;
    public event Action<string>? OnChatCommandSubmitted;
    public event Action<bool>? OnModalStateChanged;

    private PanelContainer _telemetryPanel = null!;
    private Label _telemetryHeader = null!;
    private Label _telemetryPerf = null!;
    private Label _telemetrySite = null!;
    private Label _telemetryStatus = null!;
    private Label _telemetryRagdoll = null!;
    private Label _telemetryHints = null!;

    private Control _navigatorModal = null!;
    private VBoxContainer _siteListVbox = null!;
    private string _activeSectionFilter = "All";
    private string? _expandedOptionsSiteId;
    private VBoxContainer? _designerPanel;
    private LineEdit? _designTitleInput;
    private LineEdit? _designPromptInput;
    private PanelContainer? _underConstructionBanner;
    private Label? _underConstructionLabel;
    private PanelContainer _chatPanel = null!;
    private LineEdit _chatInput = null!;
    private Label _chatLogLabel = null!;

    public bool IsModalOpen => (_navigatorModal != null && _navigatorModal.Visible) || (_chatPanel != null && _chatPanel.Visible);

    public override void _Ready()
    {
        Layer = 45;
        BuildTelemetryPanel();
        BuildNavigatorModal();
        BuildCommandChatBar();
    }

    private void BuildTelemetryPanel()
    {
        _telemetryPanel = new PanelContainer
        {
            Position = new Vector2(16, 58),
            CustomMinimumSize = new Vector2(460, 0),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _telemetryPanel.AddThemeStyleboxOverride("panel", CreateGlassStyle(new Color(0.05f, 0.08f, 0.13f, 0.86f), new Color(0.0f, 0.85f, 1.0f, 0.72f)));

        var vbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 4);
        _telemetryPanel.AddChild(vbox);

        _telemetryHeader = MakeLabel("TEST SEED 3249654f4f44954 — PROJECT GOD TEST SITES", 13, new Color(1.0f, 0.86f, 0.20f));
        _telemetryPerf = MakeLabel("FPS: -- | Active Site: --", 12, new Color(0.15f, 1.0f, 0.55f));
        _telemetrySite = MakeLabel("Pos: (0, 0, 0)", 11, new Color(0.85f, 0.94f, 1.0f));
        _telemetryStatus = MakeLabel("Status: Ready", 11, new Color(0.75f, 0.92f, 1.0f), wrap: true);
        _telemetryRagdoll = MakeLabel("Active-Ragdoll: -- | TipVel: 0.0 m/s", 11, new Color(1.0f, 0.82f, 0.45f));
        _telemetryHints = MakeLabel("[F6] Project God Test Sites | [T]/[/] Chat (/test <id>, /follow_bot, /erupt, /snowman_test, /chop)", 10, new Color(0.58f, 0.72f, 0.88f));

        vbox.AddChild(_telemetryHeader);
        vbox.AddChild(_telemetryPerf);
        vbox.AddChild(_telemetrySite);
        vbox.AddChild(_telemetryStatus);
        vbox.AddChild(_telemetryRagdoll);
        vbox.AddChild(_telemetryHints);

        AddChild(_telemetryPanel);
    }

    private void BuildNavigatorModal()
    {
        _navigatorModal = new Control
        {
            Visible = false,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        _navigatorModal.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var backdrop = new ColorRect
        {
            Color = new Color(0.02f, 0.04f, 0.08f, 0.78f),
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _navigatorModal.AddChild(backdrop);

        var center = new CenterContainer { AnchorRight = 1.0f, AnchorBottom = 1.0f };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _navigatorModal.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(720, 0) };
        card.AddThemeStyleboxOverride("panel", CreateGlassStyle(new Color(0.07f, 0.10f, 0.16f, 0.97f), new Color(0.0f, 0.90f, 1.0f, 0.85f), 20));
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 10);
        card.AddChild(vbox);

        var title = MakeLabel("TEST SEED 3249654f4f44954 — PROJECT GOD NON-OVERLAPPING TEST SITES [F6]", 16, new Color(1.0f, 0.86f, 0.22f));
        var sub = MakeLabel("Select a subsection to filter tests cleanly. Obsidian-cube bot tests tile side-by-side; snow tests live in open snowy terrain.", 11, new Color(0.70f, 0.82f, 0.96f));
        vbox.AddChild(title);
        vbox.AddChild(sub);

        var tabBar = new HBoxContainer();
        tabBar.AddThemeConstantOverride("separation", 8);
        string[] sections = { "All", "Bot Tests", "World & GPU", "Physics & Fluids", "Atmosphere & Voxels" };
        foreach (string sec in sections)
        {
            string capturedSec = sec;
            var tabBtn = new Button
            {
                Text = capturedSec == "All" ? "All Tests" : capturedSec,
                CustomMinimumSize = new Vector2(0, 30)
            };
            tabBtn.Pressed += () =>
            {
                _activeSectionFilter = capturedSec;
                RebuildSiteListRows();
            };
            tabBar.AddChild(tabBtn);
        }

        var designToggleBtn = new Button
        {
            Text = "+ Design New Test",
            CustomMinimumSize = new Vector2(150, 30)
        };
        tabBar.AddChild(designToggleBtn);
        vbox.AddChild(tabBar);

        _underConstructionBanner = new PanelContainer { Visible = false };
        _underConstructionBanner.AddThemeStyleboxOverride("panel", CreateGlassStyle(new Color(0.28f, 0.18f, 0.04f, 0.96f), new Color(1.0f, 0.72f, 0.15f, 0.95f), 10));
        _underConstructionLabel = MakeLabel("UNDER CONSTRUCTION: Sizing LLM bots & Dwarf/Elf NPCs with distilled knowledge...", 12, new Color(1.0f, 0.90f, 0.35f), wrap: true);
        _underConstructionBanner.AddChild(_underConstructionLabel);
        vbox.AddChild(_underConstructionBanner);

        var designerCard = new PanelContainer { Visible = false };
        designerCard.AddThemeStyleboxOverride("panel", CreateGlassStyle(new Color(0.09f, 0.14f, 0.22f, 0.96f), new Color(0.0f, 0.90f, 1.0f, 0.85f), 10));
        _designerPanel = new VBoxContainer();
        _designerPanel.AddThemeConstantOverride("separation", 6);
        _designerPanel.AddChild(MakeLabel("Design New Obsidian-Cube Bot Test (Dwarves & Elves + Distilled Policy Knowledge)", 12, new Color(0.0f, 0.90f, 1.0f)));
        _designTitleInput = new LineEdit { PlaceholderText = "Test Title (e.g. Dwarf & Elf Magma Avoidance)" };
        _designPromptInput = new LineEdit { PlaceholderText = "Describe scenario (e.g. 3 dwarves and 3 elves learn fire safety with distilled policy)" };
        var buildBtn = new Button { Text = "Build New Test (Adjacent Obsidian Cube)", CustomMinimumSize = new Vector2(0, 32) };
        buildBtn.Pressed += HandleDesignNewTestSubmitted;
        _designerPanel.AddChild(_designTitleInput);
        _designerPanel.AddChild(_designPromptInput);
        _designerPanel.AddChild(buildBtn);
        designerCard.AddChild(_designerPanel);
        vbox.AddChild(designerCard);

        designToggleBtn.Pressed += () =>
        {
            designerCard.Visible = !designerCard.Visible;
            if (_designerPanel != null) _designerPanel.Visible = designerCard.Visible;
        };

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(760, 400),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        _siteListVbox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _siteListVbox.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_siteListVbox);
        vbox.AddChild(scroll);

        RebuildSiteListRows();

        var closeBtn = new Button
        {
            Text = "Close [F6 / Esc]",
            CustomMinimumSize = new Vector2(160, 34)
        };
        closeBtn.Pressed += CloseAllModals;
        vbox.AddChild(closeBtn);

        AddChild(_navigatorModal);
    }

    private void RebuildSiteListRows()
    {
        if (_siteListVbox == null) return;
        foreach (Node child in _siteListVbox.GetChildren())
        {
            child.QueueFree();
        }

        var sites = TestSeedSiteRegistry.AllSites;
        for (int i = 0; i < sites.Count; i++)
        {
            var site = sites[i];
            if (_activeSectionFilter != "All" && !site.Section.Equals(_activeSectionFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var opts = TestSeedSiteRegistry.GetOptions(site.Id);
            var rowPanel = new PanelContainer();
            rowPanel.AddThemeStyleboxOverride("panel", CreateGlassStyle(new Color(0.10f, 0.15f, 0.23f, 0.92f), new Color(0.22f, 0.36f, 0.55f, 0.85f), 10));

            var outerVbox = new VBoxContainer();
            outerVbox.AddThemeConstantOverride("separation", 6);
            rowPanel.AddChild(outerVbox);

            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", 10);
            outerVbox.AddChild(hbox);

            var infoBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            infoBox.AddThemeConstantOverride("separation", 2);
            string cubeTag = site.IsObsidianCubeArena ? " [Obsidian Cube]" : "";
            infoBox.AddChild(MakeLabel($"[{site.Section} / {site.Category}]{cubeTag} {site.DisplayName}  (/test {site.Id})", 12, Colors.White));
            infoBox.AddChild(MakeLabel($"Sector: ({site.WorldX}, SurfaceY, {site.WorldZ}) | Defaults: {opts.DwarfNpcCount} Dwarves, {opts.ElfNpcCount} Elves, {opts.LlmBotCount} LLM Bots ({opts.OllamaModel})", 10, new Color(0.72f, 0.82f, 0.92f), wrap: true));
            hbox.AddChild(infoBox);

            string capturedId = site.Id;
            var optBtn = new Button
            {
                Text = "Options",
                CustomMinimumSize = new Vector2(82, 36)
            };
            optBtn.Pressed += () =>
            {
                _expandedOptionsSiteId = _expandedOptionsSiteId == capturedId ? null : capturedId;
                RebuildSiteListRows();
            };
            hbox.AddChild(optBtn);

            var btn = new Button
            {
                Text = "Teleport",
                CustomMinimumSize = new Vector2(105, 36)
            };
            btn.Pressed += () =>
            {
                CloseAllModals();
                OnTeleportRequested?.Invoke(capturedId);
            };
            hbox.AddChild(btn);

            if (_expandedOptionsSiteId == capturedId)
            {
                var optRow = new HBoxContainer();
                optRow.AddThemeConstantOverride("separation", 8);

                var dwarfBtn = new Button { Text = $"Dwarves: {opts.DwarfNpcCount} [+1]" };
                dwarfBtn.Pressed += () => { opts.DwarfNpcCount = (opts.DwarfNpcCount % 6) + 1; RebuildSiteListRows(); };
                var elfBtn = new Button { Text = $"Elves: {opts.ElfNpcCount} [+1]" };
                elfBtn.Pressed += () => { opts.ElfNpcCount = (opts.ElfNpcCount % 6) + 1; RebuildSiteListRows(); };
                var botBtn = new Button { Text = $"LLM Bots: {opts.LlmBotCount} [+1]" };
                botBtn.Pressed += () => { opts.LlmBotCount = (opts.LlmBotCount % 5) + 1; RebuildSiteListRows(); };
                var snowBtn = new Button { Text = $"Snowfall: {(opts.ContinuousSnowfall ? "ON" : "OFF")}" };
                snowBtn.Pressed += () => { opts.ContinuousSnowfall = !opts.ContinuousSnowfall; RebuildSiteListRows(); };
                var fireBtn = new Button { Text = $"Magma: {(opts.EnableMagmaHazard ? "ON" : "OFF")}" };
                fireBtn.Pressed += () => { opts.EnableMagmaHazard = !opts.EnableMagmaHazard; RebuildSiteListRows(); };

                optRow.AddChild(dwarfBtn);
                optRow.AddChild(elfBtn);
                optRow.AddChild(botBtn);
                optRow.AddChild(snowBtn);
                optRow.AddChild(fireBtn);
                outerVbox.AddChild(optRow);
            }

            _siteListVbox.AddChild(rowPanel);
        }
    }

    private void HandleDesignNewTestSubmitted()
    {
        string title = _designTitleInput?.Text ?? string.Empty;
        string prompt = _designPromptInput?.Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(prompt)) prompt = "Dwarves and Elves test distilled policy knowledge in obsidian cube";

        var (llm, dwarves, elves) = TestSeedSiteRegistry.RecommendBotAndNpcCounts(prompt);
        if (_underConstructionBanner != null && _underConstructionLabel != null)
        {
            _underConstructionBanner.Visible = true;
            _underConstructionLabel.Text =
                $"UNDER CONSTRUCTION: Building '{(string.IsNullOrWhiteSpace(title) ? "Custom Bot Test" : title)}' in adjacent 49x49x49 obsidian cube... " +
                $"Auto-sized {llm} LLM Bots + {dwarves} Dwarves + {elves} Elves with distilled knowledge of all passed tests.";
        }

        var created = TestSeedSiteRegistry.RegisterCustomBotTest(title, prompt, persistToDisk: true);
        _activeSectionFilter = "Bot Tests";
        RebuildSiteListRows();

        if (_underConstructionLabel != null)
        {
            _underConstructionLabel.Text =
                $"UNDER CONSTRUCTION -> READY: '{created.DisplayName}' (/test {created.Id}) placed at ({created.WorldX}, {created.WorldZ}) " +
                $"with {llm} LLM Bots + {dwarves} Dwarves + {elves} Elves (distilled policy loaded). Click Teleport!";
        }
        if (_designTitleInput != null) _designTitleInput.Text = string.Empty;
        if (_designPromptInput != null) _designPromptInput.Text = string.Empty;
    }

    private void BuildCommandChatBar()
    {
        _chatPanel = new PanelContainer
        {
            Visible = false,
            AnchorLeft = 0.0f,
            AnchorTop = 1.0f,
            AnchorRight = 0.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 16,
            OffsetTop = -132,
            OffsetRight = 620,
            OffsetBottom = -64
        };
        _chatPanel.AddThemeStyleboxOverride("panel", CreateGlassStyle(new Color(0.05f, 0.08f, 0.14f, 0.94f), new Color(0.0f, 0.85f, 1.0f, 0.8f), 10));

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 4);
        _chatPanel.AddChild(vbox);

        _chatLogLabel = MakeLabel("Project God Sites: /test nature_foundry | /test bot_neuro_arena | /test snow_test | /test geothermal_geyser | /test creature_bestiary", 10, new Color(0.68f, 0.86f, 1.0f));
        _chatInput = new LineEdit
        {
            PlaceholderText = "/test nature_foundry"
        };
        _chatInput.TextSubmitted += (cmd) =>
        {
            string trimmed = cmd.Trim();
            _chatInput.Text = string.Empty;
            CloseAllModals();
            if (!string.IsNullOrEmpty(trimmed))
            {
                OnChatCommandSubmitted?.Invoke(trimmed);
            }
        };

        vbox.AddChild(_chatLogLabel);
        vbox.AddChild(_chatInput);
        AddChild(_chatPanel);
    }

    public void SetTelemetryVisible(bool visible)
    {
        if (_telemetryPanel != null) _telemetryPanel.Visible = visible;
    }

    public bool IsTelemetryVisible => _telemetryPanel != null && _telemetryPanel.Visible;

    public void ToggleNavigatorModal()
    {
        if (_navigatorModal == null) return;
        bool open = !_navigatorModal.Visible;
        _chatPanel.Visible = false;
        _navigatorModal.Visible = open;
        Input.MouseMode = open ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        OnModalStateChanged?.Invoke(open);
    }

    public void OpenCommandChat(string initialPrefix = "/")
    {
        if (_chatPanel == null) return;
        _navigatorModal.Visible = false;
        _chatPanel.Visible = true;
        _chatInput.Text = initialPrefix;
        _chatInput.CaretColumn = initialPrefix.Length;
        _chatInput.GrabFocus();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        OnModalStateChanged?.Invoke(true);
    }

    public void CloseAllModals()
    {
        bool wasOpen = IsModalOpen;
        if (_navigatorModal != null) _navigatorModal.Visible = false;
        if (_chatPanel != null) _chatPanel.Visible = false;
        if (wasOpen)
        {
            OnModalStateChanged?.Invoke(false);
        }
    }

    public void SetChatStatus(string msg)
    {
        if (_chatLogLabel != null) _chatLogLabel.Text = msg;
    }

    public void UpdateTelemetry(
        int fps,
        Vector3 heroPos,
        string activeSiteId,
        string siteStatusSummary,
        string seedString,
        string heldItemName = "",
        in HeldItemPhysicsProfile heldProfile = default,
        in ActiveRagdollArmSnapshot ragdoll = default)
    {
        if (_telemetryPanel == null || !_telemetryPanel.Visible) return;

        _telemetryHeader.Text = $"TEST SEED {seedString} — SITE: /test {activeSiteId}";
        _telemetryPerf.Text = $"FPS: {fps} | Active Site: {activeSiteId} | Grounding: Real VoxelWorld Stratigraphy";
        _telemetrySite.Text = $"Hero Pos: ({heroPos.X:F1}, {heroPos.Y:F1}, {heroPos.Z:F1})";
        _telemetryStatus.Text = string.IsNullOrEmpty(siteStatusSummary) ? "Site Ready" : siteStatusSummary;
        if (!string.IsNullOrEmpty(heldItemName))
        {
            _telemetryRagdoll.Text = $"Hand: {heldItemName} ({heldProfile.MassKg:F2}kg, Q={heldProfile.QualityFactor:F2}x) | TipVel: {ragdoll.LiveTipVelocityMs:F1}m/s [{ragdoll.Phase}]";
        }
        _telemetryHints.Text = "[F6] Project God Test Sites | [T]/[/] Chat (/test <id>, /follow_bot, /erupt, /snowman_test, /chop)";
    }

    private static Label MakeLabel(string text, int fontSize, Color color, bool wrap = false)
    {
        var lbl = new Label
        {
            Text = text,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off
        };
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_color", color);
        return lbl;
    }

    private static StyleBoxFlat CreateGlassStyle(Color bg, Color border, int pad = 12)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = pad,
            ContentMarginRight = pad,
            ContentMarginTop = pad - 2,
            ContentMarginBottom = pad - 2
        };
    }
}
