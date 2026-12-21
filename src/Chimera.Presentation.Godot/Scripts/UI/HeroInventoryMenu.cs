using System;
using Godot;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Voxels;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Hybrid First-Person Survival Inventory &amp; Character Sheet.
/// Integrates:
/// 1. Minecraft 27-slot Backpack &amp; 8-slot Hotbar strip.
/// 2. Dwarf Fortress Anatomical Wound Doll &amp; Equipment Layers.
/// 3. RimWorld Need Decay Curves (Food, Rest, Joy, Mood) and Mental Break Thresholds.
/// 4. Continuous Tool Maintenance (Whetstone Honing &amp; Anvil Reforging).
/// </summary>
public partial class HeroInventoryMenu : Control
{
    public event Action? OnHoneRequested;
    public event Action? OnReforgeRequested;
    public event Action<int>? OnHotbarSlotSelected;
    public event Action<string, string>? OnArmorSlotChanged; // (slotName, itemKey)
    public event Action? OnMenuClosed;

    public bool IsOpen => Visible;

    private Label _healthTelemetryLabel = null!;
    private Label _needsTelemetryLabel = null!;
    private Label _toolConditionLabel = null!;
    private Label _materialBagTelemetryLabel = null!;
    private Button _honeButton = null!;
    private Button _reforgeButton = null!;
    private readonly Button[] _hotbarButtons = new Button[9];

    // Minecraft & DF Equipment Slots
    private Button _headSlotBtn = null!;
    private Button _torsoSlotBtn = null!;
    private Button _legsSlotBtn = null!;
    private Button _feetSlotBtn = null!;
    private Button _mainHandSlotBtn = null!;
    private Button _offHandSlotBtn = null!;

    public override void _Ready()
    {
        BuildInterface();
        Visible = false;
    }

    private void BuildInterface()
    {
        AnchorRight = 1.0f;
        AnchorBottom = 1.0f;

        // Dark modal semi-transparent backdrop
        var backdrop = new ColorRect
        {
            Color = new GColor(0.03f, 0.04f, 0.06f, 0.88f),
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        AddChild(backdrop);

        var center = new CenterContainer
        {
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        AddChild(center);

        var mainPanel = new PanelContainer();
        var style = new StyleBoxFlat
        {
            BgColor = new GColor(0.10f, 0.12f, 0.16f, 0.98f),
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 24,
            ContentMarginRight = 24,
            ContentMarginTop = 18,
            ContentMarginBottom = 18,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderColor = new GColor(0.35f, 0.55f, 0.85f, 0.9f)
        };
        mainPanel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(mainPanel);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 12);
        mainPanel.AddChild(vbox);

        // Header Title
        var header = new HBoxContainer();
        var title = new Label
        {
            Text = "HERO CHARACTER SHEET & SURVIVAL INVENTORY",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        title.AddThemeFontSizeOverride("font_size", 18);
        title.AddThemeColorOverride("font_color", new GColor(0.92f, 0.96f, 1.0f));
        header.AddChild(title);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        header.AddChild(spacer);

        var closeBtn = new Button { Text = " ✕ Close [E/Esc] " };
        closeBtn.Pressed += Close;
        header.AddChild(closeBtn);
        vbox.AddChild(header);

        var separator1 = new HSeparator();
        vbox.AddChild(separator1);

        // Three-Column Layout (Left: Backpack/Tools, Center: DF Anatomical Doll, Right: RimWorld Needs/Skills)
        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 20);
        vbox.AddChild(columns);

        // --- Column 1: Minecraft-Style Backpack & Tool Maintenance ---
        var col1 = new VBoxContainer { CustomMinimumSize = new Vector2(300, 360) };
        col1.AddThemeConstantOverride("separation", 8);
        columns.AddChild(col1);

        var col1Title = new Label { Text = "🎒 Backpack & Tools (Survival Inventory)" };
        col1Title.AddThemeFontSizeOverride("font_size", 14);
        col1Title.AddThemeColorOverride("font_color", new GColor(0.8f, 0.9f, 1.0f));
        col1.AddChild(col1Title);

        // 3x9 Storage Grid (Backpack & Storage)
        var grid = new GridContainer { Columns = 9 };
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 4);

        string[] backpackItems = {
            "⛏ Pick", "⚒ Chisel", "🔨 Warham", "🪓 Axe", "🧱 Bastion", "🤿 Mask", "🍞 Bread", "🍺 Ale", "🧪 Tinct",
            "🪖 Helm", "🥋 Mail", "🛡️ Greaves", "🥾 Boots", "🛡️ Shield", "🪙 Fe Ingot", "🪙 Cu Ingot", "🪵 Timber", "🪵 Timber",
            "🍄 Spores", "🌱 Loam", "🪨 Basalt", "🪨 Granite", "🔦 Torch", "🏹 Bow", "🎯 Bolts", "🧵 Tail", "🪣 Bucket"
        };

        for (int i = 0; i < 27; i++)
        {
            string itemText = i < backpackItems.Length ? backpackItems[i] : "";
            var slotBtn = new Button
            {
                CustomMinimumSize = new Vector2(32, 32),
                Text = itemText,
                TooltipText = $"Backpack Slot {i + 1}: {itemText}"
            };
            slotBtn.AddThemeFontSizeOverride("font_size", 9);
            int capturedIdx = i;
            slotBtn.Pressed += () => HandleBackpackItemClick(capturedIdx, itemText);
            grid.AddChild(slotBtn);
        }
        col1.AddChild(grid);

        var hotbarLabel = new Label { Text = "Equipped Hotbar (Slots 1-9):" };
        hotbarLabel.AddThemeFontSizeOverride("font_size", 12);
        col1.AddChild(hotbarLabel);

        var hotbarRow = new HBoxContainer();
        hotbarRow.AddThemeConstantOverride("separation", 4);
        string[] hotbarDefaults = { "⛏ Pick", "⚒ Chisel", "🔨 Hammer", "🪓 Axe", "🧱 Bastion", "🤿 Mask", "🍄 Spores", "🍺 Ale", "🧪 Tincture" };
        for (int i = 0; i < 9; i++)
        {
            int slotIdx = i + 1;
            var btn = new Button
            {
                CustomMinimumSize = new Vector2(32, 32),
                Text = hotbarDefaults[i],
                TooltipText = $"Hotbar Slot [{slotIdx}]: {hotbarDefaults[i]}"
            };
            btn.AddThemeFontSizeOverride("font_size", 9);
            btn.Pressed += () => OnHotbarSlotSelected?.Invoke(slotIdx);
            _hotbarButtons[i] = btn;
            hotbarRow.AddChild(btn);
        }
        col1.AddChild(hotbarRow);

        // Tool Maintenance Card
        _toolConditionLabel = new Label
        {
            Text = "Active Tool: Heavy Pickaxe\nMass: 1.80kg (100%) | Edge: 100% (S=0.85)\nExcavation Stress: 120,000 kPa | Contact: 2.0mm²",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _toolConditionLabel.AddThemeFontSizeOverride("font_size", 11);
        _toolConditionLabel.AddThemeColorOverride("font_color", new GColor(0.6f, 0.85f, 0.7f));
        col1.AddChild(_toolConditionLabel);

        var toolBtnRow = new HBoxContainer();
        _honeButton = new Button { Text = "🔪 Hone Edge [R]" };
        _honeButton.Pressed += () => OnHoneRequested?.Invoke();
        toolBtnRow.AddChild(_honeButton);

        _reforgeButton = new Button { Text = "⚒ Anvil Reforge [F]" };
        _reforgeButton.Pressed += () => OnReforgeRequested?.Invoke();
        toolBtnRow.AddChild(_reforgeButton);
        col1.AddChild(toolBtnRow);

        var bagTitle = new Label { Text = "🕳️ Material Bag of Holding (∞ Unlimited — Materials Only)" };
        bagTitle.AddThemeFontSizeOverride("font_size", 12);
        bagTitle.AddThemeColorOverride("font_color", new GColor(0.50f, 0.90f, 0.92f));
        col1.AddChild(bagTitle);

        _materialBagTelemetryLabel = new Label
        {
            Text = "Orb Familiar: ACTIVE | Total Mined: 0 (0 types)\nEmpty — mine terrain and the orb will vacuum up debris.",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _materialBagTelemetryLabel.AddThemeFontSizeOverride("font_size", 10);
        _materialBagTelemetryLabel.AddThemeColorOverride("font_color", new GColor(0.75f, 0.92f, 0.88f));
        col1.AddChild(_materialBagTelemetryLabel);

        // --- Column 2: Minecraft Paper-Doll Equipment & DF Anatomical Health ---
        var col2 = new VBoxContainer { CustomMinimumSize = new Vector2(250, 360) };
        col2.AddThemeConstantOverride("separation", 6);
        columns.AddChild(col2);

        var col2Title = new Label { Text = "🥋 Equipment Paper-Doll & DF Anatomy" };
        col2Title.AddThemeFontSizeOverride("font_size", 14);
        col2Title.AddThemeColorOverride("font_color", new GColor(0.8f, 0.9f, 1.0f));
        col2.AddChild(col2Title);

        // Paper-Doll Equipment Slots
        var equipGrid = new GridContainer { Columns = 2 };
        equipGrid.AddThemeConstantOverride("h_separation", 6);
        equipGrid.AddThemeConstantOverride("v_separation", 4);

        _headSlotBtn = CreateEquipSlotButton("🤿 Head", "🤿 Copper Respirator", "Head");
        _torsoSlotBtn = CreateEquipSlotButton("🥋 Torso", "🥋 Steel Mail", "Torso");
        _legsSlotBtn = CreateEquipSlotButton("🛡️ Legs", "🛡️ Iron Greaves", "Legs");
        _feetSlotBtn = CreateEquipSlotButton("🥾 Feet", "🥾 High Boots", "Feet");
        _mainHandSlotBtn = CreateEquipSlotButton("🗡️ Main", "⛏ Heavy Pickaxe", "MainHand");
        _offHandSlotBtn = CreateEquipSlotButton("🛡️ Off", "🛡️ Round Shield", "OffHand");

        equipGrid.AddChild(_headSlotBtn);
        equipGrid.AddChild(_torsoSlotBtn);
        equipGrid.AddChild(_legsSlotBtn);
        equipGrid.AddChild(_feetSlotBtn);
        equipGrid.AddChild(_mainHandSlotBtn);
        equipGrid.AddChild(_offHandSlotBtn);
        col2.AddChild(equipGrid);

        var dfHeader = new Label { Text = "🩺 DF Tissue Layers & Organ Status:" };
        dfHeader.AddThemeFontSizeOverride("font_size", 11);
        dfHeader.AddThemeColorOverride("font_color", new GColor(0.7f, 0.9f, 1.0f));
        col2.AddChild(dfHeader);

        _healthTelemetryLabel = new Label
        {
            Text = "• Head: Pristine [Skull, Brain, Eyes, Jaw]\n• Neck & Throat: Intact\n• Torso: Pristine [Spine, Ribs, Heart, Lungs]\n• Left Arm: Pristine [Humerus, Hand]\n• Right Arm: Pristine (Holding Pickaxe)\n• Left Leg: Pristine [Femur, Foot]\n• Right Leg: Pristine [Femur, Foot]\n\nCapacities:\n  Consciousness: 100%\n  Manipulation: 100%\n  Moving: 100%\n  Pain: 0% | Blood: 100%",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _healthTelemetryLabel.AddThemeFontSizeOverride("font_size", 10);
        _healthTelemetryLabel.AddThemeColorOverride("font_color", new GColor(0.7f, 0.9f, 0.6f));
        col2.AddChild(_healthTelemetryLabel);

        // --- Column 3: RimWorld Needs & DF Skills ---
        var col3 = new VBoxContainer { CustomMinimumSize = new Vector2(240, 360) };
        col3.AddThemeConstantOverride("separation", 8);
        columns.AddChild(col3);

        var col3Title = new Label { Text = "🧠 RimWorld Psychology & Skills" };
        col3Title.AddThemeFontSizeOverride("font_size", 14);
        col3Title.AddThemeColorOverride("font_color", new GColor(0.8f, 0.9f, 1.0f));
        col3.AddChild(col3Title);

        _needsTelemetryLabel = new Label
        {
            Text = "Needs:\n  Food / Hunger: [████████░░] 80%\n  Rest / Energy: [█████████░] 90%\n  Recreation:    [███████░░░] 70%\n  Mood:          [████████░░] 75%\n  Mental Break:  None (Threshold 20%)\n\nSkills:\n  Mining:        Level 8 (Skilled Striker)\n  Masonry:       Level 6 (Fortification Builder)\n  Blacksmithing: Level 5 (Anvil Reforging)\n  Agriculture:   Level 4 (Spore Cultivator)\n  Combat:        Level 7 (Melee Striker)",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _needsTelemetryLabel.AddThemeFontSizeOverride("font_size", 11);
        _needsTelemetryLabel.AddThemeColorOverride("font_color", new GColor(0.9f, 0.85f, 0.5f));
        col3.AddChild(_needsTelemetryLabel);
    }

    public void Open()
    {
        Visible = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public void Close()
    {
        Visible = false;
        OnMenuClosed?.Invoke();
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void UpdateTelemetry(string toolTelemetry, string healthTelemetry, string needsTelemetry, string? materialBagTelemetry = null)
    {
        if (!string.IsNullOrEmpty(toolTelemetry) && _toolConditionLabel != null)
        {
            _toolConditionLabel.Text = toolTelemetry;
        }
        if (!string.IsNullOrEmpty(healthTelemetry) && _healthTelemetryLabel != null)
        {
            _healthTelemetryLabel.Text = healthTelemetry;
        }
        if (!string.IsNullOrEmpty(needsTelemetry) && _needsTelemetryLabel != null)
        {
            _needsTelemetryLabel.Text = needsTelemetry;
        }
        if (!string.IsNullOrEmpty(materialBagTelemetry) && _materialBagTelemetryLabel != null)
        {
            _materialBagTelemetryLabel.Text = materialBagTelemetry;
        }
    }

    private Button CreateEquipSlotButton(string slotTitle, string defaultItem, string slotKey)
    {
        var btn = new Button
        {
            CustomMinimumSize = new Vector2(115, 32),
            Text = $"{defaultItem}",
            TooltipText = $"{slotTitle} Slot: {defaultItem} (Click to toggle/swap)"
        };
        btn.AddThemeFontSizeOverride("font_size", 9);
        btn.Pressed += () =>
        {
            OnArmorSlotChanged?.Invoke(slotKey, btn.Text);
        };
        return btn;
    }

    private void HandleBackpackItemClick(int slotIndex, string itemText)
    {
        if (string.IsNullOrWhiteSpace(itemText)) return;

        // Auto-route equipment items to appropriate paper-doll slots
        if (itemText.Contains("Mask") || itemText.Contains("Helm"))
        {
            _headSlotBtn.Text = itemText;
            OnArmorSlotChanged?.Invoke("Head", itemText);
        }
        else if (itemText.Contains("Mail"))
        {
            _torsoSlotBtn.Text = itemText;
            OnArmorSlotChanged?.Invoke("Torso", itemText);
        }
        else if (itemText.Contains("Greaves"))
        {
            _legsSlotBtn.Text = itemText;
            OnArmorSlotChanged?.Invoke("Legs", itemText);
        }
        else if (itemText.Contains("Boots"))
        {
            _feetSlotBtn.Text = itemText;
            OnArmorSlotChanged?.Invoke("Feet", itemText);
        }
        else if (itemText.Contains("Shield"))
        {
            _offHandSlotBtn.Text = itemText;
            OnArmorSlotChanged?.Invoke("OffHand", itemText);
        }
        else if (itemText.Contains("Pick") || itemText.Contains("Chisel") || itemText.Contains("Warham") || itemText.Contains("Axe") || itemText.Contains("Bow"))
        {
            _mainHandSlotBtn.Text = itemText;
            OnArmorSlotChanged?.Invoke("MainHand", itemText);
        }
    }
}
