using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Society;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.UI;

public enum ArchitectCategory
{
    None,
    Orders,
    Structure,
    Production,
    Zones,
    Security,
    Blueprints
}

public struct ArchitectSelection
{
    public string Name;
    public ArchitectCategory Category;
    public MaterialId Material;
    public bool IsOrder;
    public PawnJobKind JobKind;

    /// <summary>Id of the selected <see cref="StructureBlueprint"/>, or null when the selection is not a blueprint.</summary>
    public string? BlueprintId;

    public ArchitectSelection(
        string name,
        ArchitectCategory category,
        MaterialId material,
        bool isOrder = false,
        PawnJobKind jobKind = PawnJobKind.Idle)
    {
        Name = name;
        Category = category;
        Material = material;
        IsOrder = isOrder;
        BlueprintId = null;
        JobKind = jobKind != PawnJobKind.Idle
            ? jobKind
            : material != MaterialId.None
                ? PawnJobKind.ConstructStructure
                : PawnJobKind.Idle;
    }

    /// <summary>A whole-structure selection. The placement flow is: hologram preview, then a construction site.</summary>
    public static ArchitectSelection ForBlueprint(StructureBlueprint blueprint) =>
        new(blueprint.DisplayName, ArchitectCategory.Blueprints, MaterialId.None) { BlueprintId = blueprint.Id };

    public readonly bool IsBlueprint => BlueprintId != null;
}

/// <summary>
/// Dwarf Fortress &amp; RimWorld Hybrid Architect Dock + Chore Barn &amp; Town Hall Council HUD ([V] Mode).
/// Follows the 8px spacing grid (8px unit, 16px pad/gap) and Commander HUD color-job palette.
/// All building items dynamically derive from <see cref="MaterialRegistry"/> and simulation contracts.
/// </summary>
public partial class ArchitectMenu : Control
{
    // Commander HUD Palette & 8px Grid (ui-craft standard)
    private const int GridUnit = 8;
    private const int GridPad = 16;
    private const int GridGap = 16;

    private static readonly GColor ColorBase = GColor.FromHtml("#111317");
    private static readonly GColor ColorSurface = GColor.FromHtml("#191D24");
    private static readonly GColor ColorElevated = GColor.FromHtml("#222832");
    private static readonly GColor ColorBorder = GColor.FromHtml("#2D3542");
    private static readonly GColor ColorText = GColor.FromHtml("#EDEFF2");
    private static readonly GColor ColorMuted = GColor.FromHtml("#9AA4B2");
    private static readonly GColor ColorAction = GColor.FromHtml("#E09F3E");
    private static readonly GColor ColorOk = GColor.FromHtml("#3FA37C");
    private static readonly GColor ColorAlert = GColor.FromHtml("#D9534F");

    public event Action<ArchitectSelection>? OnSelectionChanged;

    // Chore Barn & Town Hall Council events (consumed by MainWorld.BuildingMode.cs)
    public event Action<uint, byte>? OnChoreAssignRequested;
    public event Action<uint>? OnChoreUnassignRequested;
    public event Action<uint, int>? OnChorePrioritizeRequested;
    public event Action<uint, ChoreStatus>? OnChoreStatusRequested;
    public event Action<byte>? OnChoreEnqueueForCompanionRequested;
    public event Action? OnCouncilSummonRequested;
    public event Action? OnCouncilAdjournRequested;
    public event Action<uint>? OnCouncilDecisionApproved;
    public event Action<uint>? OnCouncilDecisionRejected;

    private VBoxContainer _bottomDock = null!;
    private HBoxContainer _categoryBar = null!;
    private PanelContainer _subPalettePanel = null!;
    private HBoxContainer _subPaletteContainer = null!;
    private Label _activeSelectionLabel = null!;
    private Button _choreCouncilToggleBtn = null!;
    private Button _chronicleToggleBtn = null!;

    // Chore Barn & Town Hall Council Panel
    private PanelContainer _choreCouncilPanel = null!;
    private Label _councilStatusBadge = null!;
    private Button _summonCouncilBtn = null!;
    private Button _adjournCouncilBtn = null!;
    private VBoxContainer _companionRowsContainer = null!;
    private VBoxContainer _choreQueueContainer = null!;
    private HBoxContainer _councilSeatingStrip = null!;
    private VBoxContainer _councilBriefingsContainer = null!;
    private VBoxContainer _councilDecisionsContainer = null!;

    private ArchitectCategory _activeCategory = ArchitectCategory.None;
    private ArchitectSelection _currentSelection = new("None", ArchitectCategory.None, MaterialId.None);
    private long _lastRenderedBoardVersion = -1;
    private byte _selectedCompanionSlot;

    public ArchitectSelection CurrentSelection => _currentSelection;
    public bool IsChoreCouncilOpen => _choreCouncilPanel != null && _choreCouncilPanel.Visible;

    public override void _Ready()
    {
        BuildInterface();
    }

    private static StyleBoxFlat MakePanelStyle(GColor bg, GColor border, int borderWidth = 1, int padH = GridPad, int padV = GridPad, int radius = 6) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthTop = borderWidth,
        BorderWidthBottom = borderWidth,
        BorderWidthLeft = borderWidth,
        BorderWidthRight = borderWidth,
        CornerRadiusTopLeft = radius,
        CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius,
        CornerRadiusBottomRight = radius,
        ContentMarginLeft = padH,
        ContentMarginRight = padH,
        ContentMarginTop = padV,
        ContentMarginBottom = padV
    };

    private static StyleBoxFlat MakeAccentRowStyle(GColor bg, GColor leftBorder, int padH = GridPad, int padV = GridUnit) => new()
    {
        BgColor = bg,
        BorderColor = leftBorder,
        BorderWidthLeft = 3,
        BorderWidthTop = 1,
        BorderWidthRight = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomLeft = 4,
        CornerRadiusBottomRight = 4,
        ContentMarginLeft = padH,
        ContentMarginRight = padH,
        ContentMarginTop = padV,
        ContentMarginBottom = padV
    };

    private static void StyleButton(Button btn, GColor bg, GColor border, GColor textColor)
    {
        btn.AddThemeStyleboxOverride("normal", MakePanelStyle(bg, border, 1, GridPad, GridUnit, 4));
        btn.AddThemeStyleboxOverride("hover", MakePanelStyle(bg, ColorAction, 1, GridPad, GridUnit, 4));
        btn.AddThemeStyleboxOverride("pressed", MakePanelStyle(ColorBase, ColorAction, 1, GridPad, GridUnit, 4));
        btn.AddThemeColorOverride("font_color", textColor);
        btn.AddThemeColorOverride("font_hover_color", textColor);
        btn.AddThemeColorOverride("font_pressed_color", textColor);
        btn.AddThemeFontSizeOverride("font_size", 13);
    }

    private void BuildInterface()
    {
        AnchorRight = 1.0f;
        AnchorBottom = 1.0f;
        MouseFilter = MouseFilterEnum.Ignore; // Let clicks outside buttons pass to 3D world raycast

        // Dock container below top status bar
        _bottomDock = new VBoxContainer
        {
            AnchorRight = 1.0f,
            OffsetTop = 48,
            OffsetBottom = 128,
            OffsetLeft = 24,
            OffsetRight = -24,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _bottomDock.AddThemeConstantOverride("separation", GridUnit);
        AddChild(_bottomDock);
        var bottomDock = _bottomDock;

        // Active Selection Feedback Label (subtle dark pill for contrast over bright terrain)
        var selectionPill = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        };
        selectionPill.AddThemeStyleboxOverride("panel", MakePanelStyle(ColorSurface, ColorBorder, 1, GridPad, GridUnit, 4));
        _activeSelectionLabel = new Label
        {
            Text = "Architect Mode: None | Select a tool or open Chore Barn & Council",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _activeSelectionLabel.AddThemeFontSizeOverride("font_size", 12);
        _activeSelectionLabel.AddThemeColorOverride("font_color", ColorText);
        selectionPill.AddChild(_activeSelectionLabel);
        bottomDock.AddChild(selectionPill);

        // Sub-Palette Floating Bar
        _subPalettePanel = new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop
        };
        _subPalettePanel.AddThemeStyleboxOverride("panel", MakePanelStyle(ColorSurface, ColorBorder, 1, GridPad, GridUnit, 6));
        bottomDock.AddChild(_subPalettePanel);

        var subScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(400, 48),
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        _subPalettePanel.AddChild(subScroll);

        _subPaletteContainer = new HBoxContainer();
        _subPaletteContainer.AddThemeConstantOverride("separation", GridUnit);
        subScroll.AddChild(_subPaletteContainer);

        // Main Category Navigation Dock
        var dockPanel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        dockPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(ColorSurface, ColorBorder, 2, GridPad, GridUnit, 6));
        dockPanel.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        bottomDock.AddChild(dockPanel);
        bottomDock.MoveChild(dockPanel, 0);
        bottomDock.MoveChild(selectionPill, -1);

        _categoryBar = new HBoxContainer();
        _categoryBar.AddThemeConstantOverride("separation", GridUnit);
        dockPanel.AddChild(_categoryBar);

        AddCategoryButton("⛏ Orders", ArchitectCategory.Orders);
        AddCategoryButton("🧱 Structure", ArchitectCategory.Structure);
        AddCategoryButton("⚙ Production", ArchitectCategory.Production);
        AddCategoryButton("📦 Zones", ArchitectCategory.Zones);
        AddCategoryButton("🛡 Security", ArchitectCategory.Security);
        AddCategoryButton("📐 Blueprints", ArchitectCategory.Blueprints);

        _choreCouncilToggleBtn = new Button
        {
            Text = "🏛 Chore Barn & Council",
            CustomMinimumSize = new Vector2(176, 40)
        };
        StyleButton(_choreCouncilToggleBtn, ColorElevated, ColorAction, ColorAction);
        _choreCouncilToggleBtn.Pressed += ToggleChoreCouncilPanel;
        _categoryBar.AddChild(_choreCouncilToggleBtn);

        _chronicleToggleBtn = new Button
        {
            Text = "📰 Chronicle",
            CustomMinimumSize = new Vector2(128, 40)
        };
        StyleButton(_chronicleToggleBtn, ColorElevated, ColorAction, ColorAction);
        _chronicleToggleBtn.Pressed += ToggleChroniclePanel;
        _categoryBar.AddChild(_chronicleToggleBtn);

        var clearBtn = new Button
        {
            Text = "✕ Clear",
            CustomMinimumSize = new Vector2(88, 40)
        };
        StyleButton(clearBtn, ColorElevated, ColorBorder, ColorMuted);
        clearBtn.Pressed += ClearSelection;
        _categoryBar.AddChild(clearBtn);

        BuildChoreCouncilPanel();
        BuildChroniclePanel();
    }

    private void BuildChoreCouncilPanel()
    {
        _choreCouncilPanel = new PanelContainer
        {
            Visible = false,
            AnchorLeft = 0.02f,
            AnchorRight = 0.98f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.96f,
            OffsetTop = 136,
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Stop
        };
        _choreCouncilPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(ColorBase, ColorBorder, 2, GridPad, GridPad, 6));
        AddChild(_choreCouncilPanel);

        var rootVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rootVbox.AddThemeConstantOverride("separation", GridPad);
        _choreCouncilPanel.AddChild(rootVbox);

        // Header bar
        var headerBar = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        headerBar.AddThemeConstantOverride("separation", GridUnit);
        rootVbox.AddChild(headerBar);

        var titleLbl = new Label
        {
            Text = "COMMANDER [V] // CHORE BARN & TOWN HALL",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1, 0),
            ClipText = true
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 15);
        titleLbl.AddThemeColorOverride("font_color", ColorText);
        headerBar.AddChild(titleLbl);

        _councilStatusBadge = new Label
        {
            Text = "COUNCIL: DORMANT | SEATED: 0/7 | PENDING: 0"
        };
        _councilStatusBadge.AddThemeFontSizeOverride("font_size", 12);
        _councilStatusBadge.AddThemeColorOverride("font_color", ColorMuted);
        headerBar.AddChild(_councilStatusBadge);

        _summonCouncilBtn = new Button { Text = "🏛 Summon" };
        StyleButton(_summonCouncilBtn, ColorAction, ColorAction, ColorBase);
        _summonCouncilBtn.Pressed += () => OnCouncilSummonRequested?.Invoke();
        headerBar.AddChild(_summonCouncilBtn);

        _adjournCouncilBtn = new Button { Text = "Adjourn" };
        StyleButton(_adjournCouncilBtn, ColorElevated, ColorBorder, ColorMuted);
        _adjournCouncilBtn.Pressed += () => OnCouncilAdjournRequested?.Invoke();
        headerBar.AddChild(_adjournCouncilBtn);

        var closeBtn = new Button { Text = "✕" };
        StyleButton(closeBtn, ColorElevated, ColorBorder, ColorText);
        closeBtn.Pressed += CloseChoreCouncilPanel;
        headerBar.AddChild(closeBtn);

        // Two-column split (Left: Chore Barn 7 Companions + Queue; Right: Town Hall Council Summon + Sign-Off)
        var columns = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        columns.AddThemeConstantOverride("separation", GridGap);
        rootVbox.AddChild(columns);

        // Left Column: Chore Barn Designation Board
        var leftPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.15f,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1, 0),
            ClipContents = true
        };
        leftPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(ColorSurface, ColorBorder, 1, GridPad, GridPad, 6));
        columns.AddChild(leftPanel);

        var leftVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        leftVbox.AddThemeConstantOverride("separation", GridUnit);
        leftPanel.AddChild(leftVbox);

        var barnHeader = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        barnHeader.AddThemeConstantOverride("separation", GridUnit);
        leftVbox.AddChild(barnHeader);

        var barnTitle = new Label
        {
            Text = "CHORE BARN // 7 PLEDGED COMPANIONS",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClipText = true
        };
        barnTitle.AddThemeFontSizeOverride("font_size", 13);
        barnTitle.AddThemeColorOverride("font_color", ColorText);
        barnHeader.AddChild(barnTitle);

        var addChoreBtn = new Button { Text = "+ Queue Chore" };
        StyleButton(addChoreBtn, ColorElevated, ColorAction, ColorAction);
        addChoreBtn.Pressed += () => OnChoreEnqueueForCompanionRequested?.Invoke(_selectedCompanionSlot);
        barnHeader.AddChild(addChoreBtn);

        var leftScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        leftVbox.AddChild(leftScroll);

        var leftScrollInner = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        leftScrollInner.AddThemeConstantOverride("separation", GridUnit);
        leftScroll.AddChild(leftScrollInner);

        _companionRowsContainer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _companionRowsContainer.AddThemeConstantOverride("separation", GridUnit);
        leftScrollInner.AddChild(_companionRowsContainer);

        var queueLabel = new Label { Text = "DESIGNATION PRIORITY QUEUE (TOP = HIGHEST)" };
        queueLabel.AddThemeFontSizeOverride("font_size", 11);
        queueLabel.AddThemeColorOverride("font_color", ColorMuted);
        leftScrollInner.AddChild(queueLabel);

        _choreQueueContainer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _choreQueueContainer.AddThemeConstantOverride("separation", GridUnit);
        leftScrollInner.AddChild(_choreQueueContainer);

        // Right Column: Town Hall Council Summon & Commander Sign-Off Gate
        var rightPanel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 1.0f,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1, 0),
            ClipContents = true
        };
        rightPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(ColorSurface, ColorBorder, 1, GridPad, GridPad, 6));
        columns.AddChild(rightPanel);

        var rightVbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rightVbox.AddThemeConstantOverride("separation", GridUnit);
        rightPanel.AddChild(rightVbox);

        var councilTitle = new Label
        {
            Text = "TOWN HALL // COUNCIL SEATING & SIGN-OFF GATE",
            ClipText = true
        };
        councilTitle.AddThemeFontSizeOverride("font_size", 13);
        councilTitle.AddThemeColorOverride("font_color", ColorText);
        rightVbox.AddChild(councilTitle);

        var safetyNotice = new Label
        {
            Text = "Commander Sign-Off Required — Destructive/external proposals NEVER auto-execute.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(1, 0)
        };
        safetyNotice.AddThemeFontSizeOverride("font_size", 12);
        safetyNotice.AddThemeColorOverride("font_color", ColorAction);
        rightVbox.AddChild(safetyNotice);

        _councilSeatingStrip = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _councilSeatingStrip.AddThemeConstantOverride("separation", GridUnit);
        rightVbox.AddChild(_councilSeatingStrip);

        var rightScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rightVbox.AddChild(rightScroll);

        var rightScrollInner = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rightScrollInner.AddThemeConstantOverride("separation", GridUnit);
        rightScroll.AddChild(rightScrollInner);

        var decisionsHdr = new Label { Text = "QUEUED COUNCIL APPROVAL DECISIONS" };
        decisionsHdr.AddThemeFontSizeOverride("font_size", 11);
        decisionsHdr.AddThemeColorOverride("font_color", ColorMuted);
        rightScrollInner.AddChild(decisionsHdr);

        _councilDecisionsContainer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _councilDecisionsContainer.AddThemeConstantOverride("separation", GridUnit);
        rightScrollInner.AddChild(_councilDecisionsContainer);

        var briefingsHdr = new Label { Text = "COMPANION STATUS BRIEFINGS" };
        briefingsHdr.AddThemeFontSizeOverride("font_size", 11);
        briefingsHdr.AddThemeColorOverride("font_color", ColorMuted);
        rightScrollInner.AddChild(briefingsHdr);

        _councilBriefingsContainer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _councilBriefingsContainer.AddThemeConstantOverride("separation", GridUnit);
        rightScrollInner.AddChild(_councilBriefingsContainer);
    }

    public void SetCommanderDockVisible(bool visible)
    {
        if (_bottomDock != null) _bottomDock.Visible = visible;
        if (!visible && _subPalettePanel != null) _subPalettePanel.Visible = false;
    }

    public void OpenChoreCouncilPanel()
    {
        if (_choreCouncilPanel == null) return;
        CloseChroniclePanel();
        _subPalettePanel.Visible = false;
        _activeCategory = ArchitectCategory.None;
        _choreCouncilPanel.Visible = true;
        _lastRenderedBoardVersion = -1;
        StyleButton(_choreCouncilToggleBtn, ColorAction, ColorAction, ColorBase);
    }

    public void CloseChoreCouncilPanel()
    {
        if (_choreCouncilPanel == null) return;
        _choreCouncilPanel.Visible = false;
        StyleButton(_choreCouncilToggleBtn, ColorElevated, ColorAction, ColorAction);
    }

    public void ToggleChoreCouncilPanel()
    {
        if (IsChoreCouncilOpen) CloseChoreCouncilPanel();
        else OpenChoreCouncilPanel();
    }

    /// <summary>
    /// Refreshes the Chore Barn &amp; Town Hall Council UI when the simulation snapshot version advances.
    /// </summary>
    public void UpdateChoreCouncilState(
        long version,
        in ChoreBarnBoardTelemetry telemetry,
        ReadOnlySpan<CompanionChoreSlotState> slots,
        ReadOnlySpan<string> companionNames,
        ReadOnlySpan<CompanionOathState> companionOaths,
        ReadOnlySpan<ChoreBarnItem> chores,
        ReadOnlySpan<CouncilDecisionEntry> decisions)
    {
        if (_choreCouncilPanel == null || !_choreCouncilPanel.Visible) return;
        if (version == _lastRenderedBoardVersion) return;
        _lastRenderedBoardVersion = version;

        string phaseLabel = telemetry.Phase switch
        {
            CouncilPhase.Summoning => "SUMMONING",
            CouncilPhase.SeatedInSession => "SEATED IN SESSION",
            CouncilPhase.Adjourned => "ADJOURNED",
            _ => "DORMANT"
        };
        _councilStatusBadge.Text = $"COUNCIL: {phaseLabel} | SEATED: {telemetry.SeatedCount}/7 | CHORES: {telemetry.ActiveChoreCount} | PENDING: {telemetry.PendingDecisionCount}";
        _councilStatusBadge.AddThemeColorOverride("font_color",
            telemetry.PendingDecisionCount > 0 ? ColorAction :
            telemetry.Phase == CouncilPhase.SeatedInSession ? ColorOk : ColorMuted);

        _summonCouncilBtn.Disabled = telemetry.Phase is CouncilPhase.Summoning or CouncilPhase.SeatedInSession;
        _adjournCouncilBtn.Disabled = telemetry.Phase is CouncilPhase.Dormant or CouncilPhase.Adjourned;

        RebuildCompanionRows(slots, companionNames, companionOaths);
        RebuildChoreQueueRows(chores, companionNames);
        RebuildCouncilSeatingStrip(slots, companionNames);
        RebuildCouncilDecisions(decisions, companionNames);
        RebuildCouncilBriefings(slots, companionNames, companionOaths);
    }

    private void RebuildCompanionRows(
        ReadOnlySpan<CompanionChoreSlotState> slots,
        ReadOnlySpan<string> names,
        ReadOnlySpan<CompanionOathState> oaths)
    {
        ClearContainer(_companionRowsContainer);

        for (int i = 0; i < slots.Length; i++)
        {
            ref readonly var s = ref slots[i];
            string compName = i < names.Length && !string.IsNullOrEmpty(names[i]) ? names[i] : $"Companion #{i + 1}";
            var oath = i < oaths.Length ? oaths[i] : CompanionOathState.Pledged;
            bool lowMorale = s.Morale01 < 0.35f;
            GColor statusColor = s.Status switch
            {
                ChoreStatus.Working => ColorAction,
                ChoreStatus.Blocked => ColorAlert,
                ChoreStatus.Done => ColorOk,
                _ => ColorMuted
            };

            var rowPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            rowPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(
                ColorElevated,
                _selectedCompanionSlot == i ? ColorAction : ColorBorder,
                1, GridUnit, 4, 4));
            _companionRowsContainer.AddChild(rowPanel);

            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", GridUnit);
            rowPanel.AddChild(hbox);

            byte slotByte = (byte)i;
            var selectBtn = new Button
            {
                Text = $"[{i + 1}] {compName}",
                CustomMinimumSize = new Vector2(108, 26),
                ClipText = true
            };
            StyleButton(selectBtn, ColorSurface, _selectedCompanionSlot == i ? ColorAction : ColorBorder, ColorText);
            selectBtn.Pressed += () =>
            {
                _selectedCompanionSlot = slotByte;
                _lastRenderedBoardVersion = -1;
            };
            hbox.AddChild(selectBtn);

            var roleLbl = new Label
            {
                Text = $"{s.ActiveCategory}",
                CustomMinimumSize = new Vector2(88, 0),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ClipText = true
            };
            roleLbl.AddThemeFontSizeOverride("font_size", 12);
            roleLbl.AddThemeColorOverride("font_color", ColorMuted);
            hbox.AddChild(roleLbl);

            var moraleBar = new ProgressBar
            {
                MinValue = 0,
                MaxValue = 100,
                Value = MathF.Round(s.Morale01 * 100f),
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(64, 8),
                SizeFlagsVertical = SizeFlags.ShrinkCenter
            };
            moraleBar.AddThemeStyleboxOverride("background", MakePanelStyle(ColorBase, ColorBorder, 1, 0, 0, 4));
            moraleBar.AddThemeStyleboxOverride("fill", MakePanelStyle(lowMorale ? ColorAlert : ColorOk, lowMorale ? ColorAlert : ColorOk, 0, 0, 0, 4));
            hbox.AddChild(moraleBar);

            var moralePct = new Label
            {
                Text = $"{s.Morale01 * 100f:F0}%",
                CustomMinimumSize = new Vector2(36, 0)
            };
            moralePct.AddThemeFontSizeOverride("font_size", 12);
            moralePct.AddThemeColorOverride("font_color", lowMorale ? ColorAlert : ColorOk);
            hbox.AddChild(moralePct);

            var stateBadge = new Label
            {
                Text = s.Status.ToString().ToUpperInvariant(),
                CustomMinimumSize = new Vector2(64, 0),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            stateBadge.AddThemeFontSizeOverride("font_size", 11);
            stateBadge.AddThemeColorOverride("font_color", statusColor);
            hbox.AddChild(stateBadge);
        }
    }

    private void RebuildChoreQueueRows(ReadOnlySpan<ChoreBarnItem> chores, ReadOnlySpan<string> names)
    {
        ClearContainer(_choreQueueContainer);

        if (chores.Length == 0)
        {
            var emptyLbl = new Label { Text = "No queued chores. Drag in [V] mode or click '+ Queue Colony Chore'." };
            emptyLbl.AddThemeFontSizeOverride("font_size", 12);
            emptyLbl.AddThemeColorOverride("font_color", ColorMuted);
            _choreQueueContainer.AddChild(emptyLbl);
            return;
        }

        int shown = Math.Min(chores.Length, 10);
        for (int i = 0; i < shown; i++)
        {
            ref readonly var c = ref chores[i];
            string assignee = c.AssignedCompanionSlot < names.Length && !string.IsNullOrEmpty(names[c.AssignedCompanionSlot])
                ? names[c.AssignedCompanionSlot]
                : (c.AssignedCompanionSlot < ChoreBarnCouncilBoard.CompanionCount ? $"#{c.AssignedCompanionSlot + 1}" : "Unassigned");

            GColor statusCol = c.Status switch
            {
                ChoreStatus.Working => ColorAction,
                ChoreStatus.Blocked => ColorAlert,
                ChoreStatus.Done => ColorOk,
                _ => ColorMuted
            };

            var rowPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            rowPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(ColorElevated, ColorBorder, 1, GridPad, GridUnit, 4));
            _choreQueueContainer.AddChild(rowPanel);

            var hbox = new HBoxContainer();
            hbox.AddThemeConstantOverride("separation", GridUnit);
            rowPanel.AddChild(hbox);

            var label = new Label
            {
                Text = $"#{c.PriorityRank + 1} {c.Category} ({c.Order.TargetX},{c.Order.TargetY},{c.Order.TargetZ}) -> {assignee}",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(1, 0),
                ClipText = true
            };
            label.AddThemeFontSizeOverride("font_size", 11);
            label.AddThemeColorOverride("font_color", ColorText);
            hbox.AddChild(label);

            var stLbl = new Label
            {
                Text = c.Status.ToString().ToUpperInvariant(),
                CustomMinimumSize = new Vector2(56, 0)
            };
            stLbl.AddThemeFontSizeOverride("font_size", 11);
            stLbl.AddThemeColorOverride("font_color", statusCol);
            hbox.AddChild(stLbl);

            uint cid = c.ChoreId;
            var upBtn = new Button { Text = "▲" };
            StyleButton(upBtn, ColorSurface, ColorBorder, ColorText);
            upBtn.Pressed += () => OnChorePrioritizeRequested?.Invoke(cid, -1);
            hbox.AddChild(upBtn);

            var downBtn = new Button { Text = "▼" };
            StyleButton(downBtn, ColorSurface, ColorBorder, ColorText);
            downBtn.Pressed += () => OnChorePrioritizeRequested?.Invoke(cid, +1);
            hbox.AddChild(downBtn);

            if (c.AssignedCompanionSlot == ChoreBarnCouncilBoard.UnassignedSlot)
            {
                var assignBtn = new Button { Text = $"Assign #{_selectedCompanionSlot + 1}" };
                StyleButton(assignBtn, ColorSurface, ColorAction, ColorAction);
                byte targetSlot = _selectedCompanionSlot;
                assignBtn.Pressed += () => OnChoreAssignRequested?.Invoke(cid, targetSlot);
                hbox.AddChild(assignBtn);
            }
            else if (c.Status != ChoreStatus.Done)
            {
                var unassignBtn = new Button { Text = "Unassign" };
                StyleButton(unassignBtn, ColorSurface, ColorBorder, ColorMuted);
                unassignBtn.Pressed += () => OnChoreUnassignRequested?.Invoke(cid);
                hbox.AddChild(unassignBtn);

                var doneBtn = new Button { Text = "Done" };
                StyleButton(doneBtn, ColorSurface, ColorOk, ColorOk);
                doneBtn.Pressed += () => OnChoreStatusRequested?.Invoke(cid, ChoreStatus.Done);
                hbox.AddChild(doneBtn);
            }
        }
    }

    private void RebuildCouncilSeatingStrip(ReadOnlySpan<CompanionChoreSlotState> slots, ReadOnlySpan<string> names)
    {
        ClearContainer(_councilSeatingStrip);
        for (int i = 0; i < slots.Length; i++)
        {
            bool seated = slots[i].SeatedAtCouncil != 0;
            string compName = i < names.Length && !string.IsNullOrEmpty(names[i]) ? names[i] : $"C{i + 1}";
            string shortName = compName.Length > 7 ? compName[..7] : compName;

            var chip = new PanelContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(48, 0)
            };
            chip.AddThemeStyleboxOverride("panel", MakePanelStyle(
                seated ? ColorElevated : ColorBase,
                seated ? ColorOk : ColorBorder,
                1, 4, 4, 4));
            _councilSeatingStrip.AddChild(chip);

            var lbl = new Label
            {
                Text = $"{shortName}\n{(seated ? "SEATED" : "STAND")}",
                HorizontalAlignment = HorizontalAlignment.Center,
                ClipText = true
            };
            lbl.AddThemeFontSizeOverride("font_size", 10);
            lbl.AddThemeColorOverride("font_color", seated ? ColorOk : ColorMuted);
            chip.AddChild(lbl);
        }
    }

    private void RebuildCouncilDecisions(ReadOnlySpan<CouncilDecisionEntry> decisions, ReadOnlySpan<string> names)
    {
        ClearContainer(_councilDecisionsContainer);

        if (decisions.Length == 0)
        {
            var noneLbl = new Label { Text = "No council proposals queued. Summon Council to collect briefings." };
            noneLbl.AddThemeFontSizeOverride("font_size", 12);
            noneLbl.AddThemeColorOverride("font_color", ColorMuted);
            _councilDecisionsContainer.AddChild(noneLbl);
            return;
        }

        for (int i = 0; i < decisions.Length; i++)
        {
            ref readonly var d = ref decisions[i];
            string proposer = d.ProposerCompanionSlot < names.Length && !string.IsNullOrEmpty(names[d.ProposerCompanionSlot])
                ? names[d.ProposerCompanionSlot]
                : $"Companion #{d.ProposerCompanionSlot + 1}";

            GColor accent = d.Resolution switch
            {
                CouncilDecisionResolution.Approved => ColorOk,
                CouncilDecisionResolution.Rejected => ColorAlert,
                _ => d.IsDestructiveOrExternal != 0 ? ColorAlert : ColorAction
            };

            var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            card.AddThemeStyleboxOverride("panel", MakeAccentRowStyle(ColorBase, accent, GridPad, GridUnit));
            _councilDecisionsContainer.AddChild(card);

            var vbox = new VBoxContainer();
            vbox.AddThemeConstantOverride("separation", GridUnit);
            card.AddChild(vbox);

            string tag = d.IsDestructiveOrExternal != 0 ? "[DESTRUCTIVE/EXTERNAL] " : "";
            string resText = d.Resolution switch
            {
                CouncilDecisionResolution.Approved => d.ExecutedFlag != 0 ? "APPROVED & EXECUTED" : "APPROVED",
                CouncilDecisionResolution.Rejected => "REJECTED (BLOCKED)",
                _ => "PENDING SIGN-OFF"
            };

            var lbl = new Label
            {
                Text = $"{tag}{d.Kind} @ ({d.TargetX},{d.TargetY},{d.TargetZ}) — Proposed by {proposer} [{resText}]",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(1, 0)
            };
            lbl.AddThemeFontSizeOverride("font_size", 12);
            lbl.AddThemeColorOverride("font_color", ColorText);
            vbox.AddChild(lbl);

            if (d.Resolution == CouncilDecisionResolution.Pending)
            {
                var btnRow = new HBoxContainer();
                btnRow.AddThemeConstantOverride("separation", GridUnit);
                vbox.AddChild(btnRow);

                uint did = d.DecisionId;
                var approveBtn = new Button { Text = "✓ Approve Sign-Off" };
                StyleButton(approveBtn, ColorElevated, ColorOk, ColorOk);
                approveBtn.Pressed += () => OnCouncilDecisionApproved?.Invoke(did);
                btnRow.AddChild(approveBtn);

                var rejectBtn = new Button { Text = "✕ Reject" };
                StyleButton(rejectBtn, ColorElevated, ColorAlert, ColorAlert);
                rejectBtn.Pressed += () => OnCouncilDecisionRejected?.Invoke(did);
                btnRow.AddChild(rejectBtn);
            }
        }
    }

    private void RebuildCouncilBriefings(
        ReadOnlySpan<CompanionChoreSlotState> slots,
        ReadOnlySpan<string> names,
        ReadOnlySpan<CompanionOathState> oaths)
    {
        ClearContainer(_councilBriefingsContainer);

        for (int i = 0; i < slots.Length; i++)
        {
            ref readonly var s = ref slots[i];
            string compName = i < names.Length && !string.IsNullOrEmpty(names[i]) ? names[i] : $"Companion #{i + 1}";
            var oath = i < oaths.Length ? oaths[i] : CompanionOathState.Pledged;
            bool alert = s.Morale01 < 0.35f || s.Status == ChoreStatus.Blocked;

            var note = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            note.AddThemeStyleboxOverride("panel", MakeAccentRowStyle(ColorBase, alert ? ColorAlert : ColorAction, GridPad, GridUnit));
            _councilBriefingsContainer.AddChild(note);

            string seatText = s.SeatedAtCouncil != 0 ? "Seated" : "On Duty";
            var lbl = new Label
            {
                Text = $"{compName} ({oath} · {seatText}): {s.ActiveCategory} [{s.Status}] | Morale {s.Morale01 * 100f:F0}% | Done {s.CompletedCount}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            lbl.AddThemeFontSizeOverride("font_size", 12);
            lbl.AddThemeColorOverride("font_color", alert ? ColorAlert : ColorText);
            note.AddChild(lbl);
        }
    }

    private static void ClearContainer(Container container)
    {
        foreach (var child in container.GetChildren())
        {
            child.QueueFree();
        }
    }

    private void AddCategoryButton(string text, ArchitectCategory category)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(104, 36)
        };
        StyleButton(btn, ColorElevated, ColorBorder, ColorText);
        btn.Pressed += () => ToggleCategory(category);
        _categoryBar.AddChild(btn);
    }

    private void ToggleCategory(ArchitectCategory category)
    {
        if (_activeCategory == category && _subPalettePanel.Visible)
        {
            _subPalettePanel.Visible = false;
            _activeCategory = ArchitectCategory.None;
            return;
        }

        CloseChoreCouncilPanel();
        CloseChroniclePanel();
        _activeCategory = category;
        _subPalettePanel.Visible = true;
        PopulateSubPalette(category);
    }

    private void PopulateSubPalette(ArchitectCategory category)
    {
        foreach (var child in _subPaletteContainer.GetChildren())
        {
            child.QueueFree();
        }

        var items = GetItemsForCategory(category);
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var btn = new Button
            {
                Text = item.Name,
                CustomMinimumSize = new Vector2(100, 34)
            };
            StyleButton(btn, ColorElevated, ColorBorder, ColorText);
            btn.Pressed += () => SelectItem(item);
            _subPaletteContainer.AddChild(btn);
        }
    }

    private void SelectItem(ArchitectSelection item)
    {
        _currentSelection = item;
        _activeSelectionLabel.Text = item.IsBlueprint
            ? $"Blueprint: [{item.Name}] | Left-Click to place, [R] to rotate 90°, Right-Click to cancel"
            : $"Active Tool: [{item.Name}] | Left-Click to apply/mine, Right-Click to place";
        OnSelectionChanged?.Invoke(item);
    }

    /// <summary>
    /// Selects a blueprint by its catalog id (used by the Command Chat <c>/blueprint</c> command).
    /// Returns false if the id is not in <see cref="BlueprintCatalog"/>.
    /// </summary>
    public bool SelectBlueprint(string blueprintId)
    {
        var blueprint = BlueprintCatalog.Get(blueprintId);
        if (blueprint == null) return false;
        if (_activeCategory != ArchitectCategory.Blueprints || !_subPalettePanel.Visible)
        {
            ToggleCategory(ArchitectCategory.Blueprints);
        }
        SelectItem(ArchitectSelection.ForBlueprint(blueprint));
        return true;
    }

    public void ClearSelection()
    {
        _currentSelection = new ArchitectSelection("None", ArchitectCategory.None, MaterialId.None);
        _subPalettePanel.Visible = false;
        _activeCategory = ArchitectCategory.None;
        _activeSelectionLabel.Text = "Architect Mode: None | Select a tool or open Chore Barn & Council";
        OnSelectionChanged?.Invoke(_currentSelection);
    }

    private List<ArchitectSelection> GetItemsForCategory(ArchitectCategory cat)
    {
        var list = new List<ArchitectSelection>();
        switch (cat)
        {
            case ArchitectCategory.Orders:
                list.Add(new ArchitectSelection("⛏ Mine Voxel", cat, MaterialId.None, isOrder: true, jobKind: PawnJobKind.MineVoxel));
                list.Add(new ArchitectSelection("🧹 Clear Silt", cat, MaterialId.None, isOrder: true, jobKind: PawnJobKind.ClearSilt));
                list.Add(new ArchitectSelection("🪓 Fell Flora", cat, MaterialId.None, isOrder: true, jobKind: PawnJobKind.FellFlora));
                list.Add(new ArchitectSelection("🍄 Harvest Crop", cat, MaterialId.None, isOrder: true, jobKind: PawnJobKind.HarvestCrop));
                list.Add(new ArchitectSelection("📦 Haul To Stockpile", cat, MaterialId.None, isOrder: true, jobKind: PawnJobKind.HaulToStockpile));
                list.Add(new ArchitectSelection("✨ Smooth Rock", cat, MaterialId.None, isOrder: true, jobKind: PawnJobKind.SmoothRock));
                list.Add(new ArchitectSelection("❌ Deconstruct", cat, MaterialId.None, isOrder: true, jobKind: PawnJobKind.MineVoxel));
                break;

            case ArchitectCategory.Structure:
                list.Add(new ArchitectSelection("🧱 Limestone Wall", cat, MaterialId.RockLimestone, isOrder: false, jobKind: PawnJobKind.ConstructStructure));
                list.Add(new ArchitectSelection("🛡 Granite Bastion", cat, MaterialId.RockGranite, isOrder: false, jobKind: PawnJobKind.ConstructStructure));
                list.Add(new ArchitectSelection("🌋 Basalt Wall", cat, MaterialId.RockBasalt, isOrder: false, jobKind: PawnJobKind.ConstructStructure));
                list.Add(new ArchitectSelection("🪵 Oak Timber", cat, MaterialId.WoodOak, isOrder: false, jobKind: PawnJobKind.ConstructStructure));
                list.Add(new ArchitectSelection("🏛 Marble Tile", cat, MaterialId.RockMarble, isOrder: false, jobKind: PawnJobKind.ConstructStructure));
                list.Add(new ArchitectSelection("🌱 Loam Soil", cat, MaterialId.SoilLoam, isOrder: false, jobKind: PawnJobKind.ConstructStructure));
                break;

            case ArchitectCategory.Production:
                list.Add(new ArchitectSelection("⚒ Mason Bench", cat, MaterialId.RockGranite));
                list.Add(new ArchitectSelection("🔨 Metalsmith Forge", cat, MaterialId.RockBasalt));
                list.Add(new ArchitectSelection("🔥 Smelter Furnace", cat, MaterialId.RockBasalt));
                list.Add(new ArchitectSelection("🍺 Ferment Still", cat, MaterialId.WoodOak));
                list.Add(new ArchitectSelection("🍄 Crop Plot", cat, MaterialId.FloraPlumpHelmet));
                break;

            case ArchitectCategory.Zones:
                list.Add(new ArchitectSelection("📦 Stockpile: Ore", cat, MaterialId.None, isOrder: true));
                list.Add(new ArchitectSelection("🪨 Stockpile: Stone", cat, MaterialId.None, isOrder: true));
                list.Add(new ArchitectSelection("🌱 Growing Zone", cat, MaterialId.None, isOrder: true));
                list.Add(new ArchitectSelection("🛏 Living Quarters", cat, MaterialId.None, isOrder: true));
                list.Add(new ArchitectSelection("🛡 Shelter Bunker", cat, MaterialId.None, isOrder: true));
                break;

            case ArchitectCategory.Blueprints:
                // The list comes from the Core catalog: a new blueprint there appears here with no UI change.
                foreach (var blueprint in BlueprintCatalog.AllBlueprints)
                {
                    list.Add(ArchitectSelection.ForBlueprint(blueprint));
                }
                break;

            case ArchitectCategory.Security:
                list.Add(new ArchitectSelection("🛤 Minecart Rail", cat, MaterialId.MetalIron));
                list.Add(new ArchitectSelection("🛑 Buffer Stop", cat, MaterialId.MetalSteel));
                list.Add(new ArchitectSelection("🏹 Ballista", cat, MaterialId.WoodOak));
                list.Add(new ArchitectSelection("🗡 Spike Trap", cat, MaterialId.MetalBronze));
                list.Add(new ArchitectSelection("🌉 Drawbridge", cat, MaterialId.WoodOak));
                break;
        }

        return list;
    }
}
