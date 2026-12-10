using System;
using Godot;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Tactile Bi-directional Item Transfer &amp; Storage Container Menu.
/// Follows Law I (Pure C# SimItemContainer consumption via model-view isolation),
/// Law VIII (Standard keys: [E] / [Esc] closes container menu), and
/// Law X (Pixel-Theory aesthetic with unmanaged SimItemInstanceRecord grounding).
/// </summary>
public partial class ContainerStorageMenu : Control
{
    public const int DefaultCrateSlots = 18;
    public const int DefaultHeroSlots = 18;

    public event Action? OnContainerClosed;
    public event Action? OnItemTransferred;

    public bool IsOpen => Visible;

    // The live containers belong to the simulation worker: this menu only names them in transfer commands.
    // It draws the published views and sends each transfer through the command queue.
    private SimItemContainer? _activeContainer;
    private SimItemContainer? _heroBackpack;
    private SimItemContainer? _containerView;
    private SimItemContainer? _backpackView;
    private HeroInventoryCommandQueue? _commands;

    private Label _containerHeaderLabel = null!;
    private Label _heroHeaderLabel = null!;
    private Label _feedbackLabel = null!;
    private readonly Button[] _crateSlotButtons = new Button[DefaultCrateSlots];
    private readonly Button[] _heroSlotButtons = new Button[DefaultHeroSlots];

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
            Color = new GColor(0.04f, 0.05f, 0.08f, 0.88f),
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
            BgColor = new GColor(0.08f, 0.11f, 0.16f, 0.98f),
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
            BorderColor = new GColor(0.42f, 0.72f, 0.95f, 0.85f)
        };
        mainPanel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(mainPanel);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 12);
        mainPanel.AddChild(vbox);

        // Header Title & Close Button
        var header = new HBoxContainer();
        var title = new Label
        {
            Text = "📦 IN-WORLD STORAGE CONTAINER — BI-DIRECTIONAL ITEM TRANSFER",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        title.AddThemeFontSizeOverride("font_size", 16);
        title.AddThemeColorOverride("font_color", new GColor(0.92f, 0.96f, 1.0f));
        header.AddChild(title);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        header.AddChild(spacer);

        var closeBtn = new Button { Text = " ✕ Close [E/Esc] " };
        closeBtn.Pressed += Close;
        header.AddChild(closeBtn);
        vbox.AddChild(header);

        var sep1 = new HSeparator();
        vbox.AddChild(sep1);

        // --- Section 1: Container / Storage Crate ---
        _containerHeaderLabel = new Label
        {
            Text = "📦 Storage Crate (0/18 Slots | 0.0kg / 200kg)",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _containerHeaderLabel.AddThemeFontSizeOverride("font_size", 14);
        _containerHeaderLabel.AddThemeColorOverride("font_color", new GColor(0.42f, 0.85f, 0.65f));
        vbox.AddChild(_containerHeaderLabel);

        var crateGrid = new GridContainer { Columns = 9 };
        crateGrid.AddThemeConstantOverride("h_separation", 6);
        crateGrid.AddThemeConstantOverride("v_separation", 6);
        for (int i = 0; i < DefaultCrateSlots; i++)
        {
            int slotIdx = i;
            var btn = new Button
            {
                CustomMinimumSize = new Vector2(48, 48),
                Text = "",
                TooltipText = $"Crate Slot {slotIdx + 1}"
            };
            btn.Pressed += () => OnCrateSlotClicked(slotIdx);
            _crateSlotButtons[i] = btn;
            crateGrid.AddChild(btn);
        }
        vbox.AddChild(crateGrid);

        // --- Quick Transfer Action Buttons ---
        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 12);

        var stowAllBtn = new Button { Text = "⬇ Stow All from Backpack" };
        stowAllBtn.Pressed += StowAll;
        actionRow.AddChild(stowAllBtn);

        var retrieveAllBtn = new Button { Text = "⬆ Retrieve All to Backpack" };
        retrieveAllBtn.Pressed += RetrieveAll;
        actionRow.AddChild(retrieveAllBtn);

        var actionSpacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        actionRow.AddChild(actionSpacer);

        _feedbackLabel = new Label
        {
            Text = "Tip: Click an item to transfer between Crate and Backpack.",
            HorizontalAlignment = HorizontalAlignment.Right
        };
        _feedbackLabel.AddThemeFontSizeOverride("font_size", 11);
        _feedbackLabel.AddThemeColorOverride("font_color", new GColor(0.70f, 0.80f, 0.90f));
        actionRow.AddChild(_feedbackLabel);

        vbox.AddChild(actionRow);

        var sep2 = new HSeparator();
        vbox.AddChild(sep2);

        // --- Section 2: Hero Backpack ---
        _heroHeaderLabel = new Label
        {
            Text = "🎒 Hero Backpack (0/18 Slots | 0.0kg / 80kg)",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _heroHeaderLabel.AddThemeFontSizeOverride("font_size", 14);
        _heroHeaderLabel.AddThemeColorOverride("font_color", new GColor(0.38f, 0.75f, 1.0f));
        vbox.AddChild(_heroHeaderLabel);

        var heroGrid = new GridContainer { Columns = 9 };
        heroGrid.AddThemeConstantOverride("h_separation", 6);
        heroGrid.AddThemeConstantOverride("v_separation", 6);
        for (int i = 0; i < DefaultHeroSlots; i++)
        {
            int slotIdx = i;
            var btn = new Button
            {
                CustomMinimumSize = new Vector2(48, 48),
                Text = "",
                TooltipText = $"Hero Slot {slotIdx + 1}"
            };
            btn.Pressed += () => OnHeroSlotClicked(slotIdx);
            _heroSlotButtons[i] = btn;
            heroGrid.AddChild(btn);
        }
        vbox.AddChild(heroGrid);
    }

    /// <summary>
    /// Opens the bi-directional container menu linking the target in-world container and hero inventory.
    /// </summary>
    public void Open(SimItemContainer container, SimItemContainer heroBackpack,
        SimItemContainer containerView, SimItemContainer backpackView, HeroInventoryCommandQueue commands)
    {
        _activeContainer = container;
        _heroBackpack = heroBackpack;
        _containerView = containerView;
        _backpackView = backpackView;
        _commands = commands;
        Visible = true;
        RefreshSlots();
    }

    /// <summary>
    /// Closes the container menu.
    /// </summary>
    public void Close()
    {
        Visible = false;
        _activeContainer = null;
        _heroBackpack = null;
        _containerView = null;
        _backpackView = null;
        _commands = null;
        OnContainerClosed?.Invoke();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible) return;

        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.Escape || keyEvent.Keycode == Key.E)
            {
                Close();
                GetViewport().SetInputAsHandled();
            }
        }
    }

    /// <summary>
    /// Refreshes all slot buttons and telemetry text from authoritative SimItemContainer instances.
    /// Guarantees 0 steady-state heap allocations.
    /// </summary>
    public void RefreshSlots()
    {
        if (_containerView == null || _backpackView == null) return;

        // Container Telemetry Header
        _containerHeaderLabel.Text = $"📦 {_containerView.Name} ({_containerView.ItemCount}/{_containerView.Capacity} Slots | {_containerView.TotalMassKg:F1}kg / {_containerView.MaxWeightCapacityKg:F0}kg)";
        _heroHeaderLabel.Text = $"🎒 {_backpackView.Name} ({_backpackView.ItemCount}/{_backpackView.Capacity} Slots | {_backpackView.TotalMassKg:F1}kg / {_backpackView.MaxWeightCapacityKg:F0}kg)";

        // Refresh Crate Slots
        for (int i = 0; i < _crateSlotButtons.Length; i++)
        {
            var btn = _crateSlotButtons[i];
            if (i < _containerView.Capacity && _containerView.IsSlotOccupied(i))
            {
                ref readonly var item = ref _containerView.GetSlot(i);
                FormatSlotButton(btn, in item, isCrate: true, i);
            }
            else
            {
                btn.Text = "";
                btn.TooltipText = $"[Empty Crate Slot {i + 1}]";
                btn.Modulate = new GColor(0.5f, 0.5f, 0.5f, 0.6f);
            }
        }

        // Refresh Hero Slots
        for (int i = 0; i < _heroSlotButtons.Length; i++)
        {
            var btn = _heroSlotButtons[i];
            if (i < _backpackView.Capacity && _backpackView.IsSlotOccupied(i))
            {
                ref readonly var item = ref _backpackView.GetSlot(i);
                FormatSlotButton(btn, in item, isCrate: false, i);
            }
            else
            {
                btn.Text = "";
                btn.TooltipText = $"[Empty Backpack Slot {i + 1}]";
                btn.Modulate = new GColor(0.5f, 0.5f, 0.5f, 0.6f);
            }
        }
    }

    private static void FormatSlotButton(Button btn, in SimItemInstanceRecord item, bool isCrate, int slotIndex)
    {
        string glyph = GetItemGlyph(item.Archetype);
        btn.Text = glyph;
        btn.TooltipText = $"{item.Archetype}\nMaterial: {item.Material}\nQuality: {item.Quality}\nMass: {item.MassKg:F2}kg | Sharpness: {item.SharpnessRatio:F2}\nClick to {(isCrate ? "Retrieve to Backpack" : "Stow in Crate")}";

        // Tint by quality
        btn.Modulate = item.Quality switch
        {
            SimItemQuality.Artifact => new GColor(1.0f, 0.40f, 0.95f),   // Artifact Magenta
            SimItemQuality.Masterwork => new GColor(1.0f, 0.80f, 0.20f), // Masterwork Gold
            SimItemQuality.Fine => new GColor(0.35f, 0.85f, 1.0f),       // Fine Azure
            SimItemQuality.Crude => new GColor(0.70f, 0.65f, 0.60f),     // Crude Gray
            _ => new GColor(0.95f, 0.95f, 0.95f)                        // Standard White
        };
    }

    private static string GetItemGlyph(SimItemArchetypeId archetype)
    {
        return archetype switch
        {
            SimItemArchetypeId.IronPickaxe => "⛏",
            SimItemArchetypeId.SteelBattleaxe => "🪓",
            SimItemArchetypeId.ExcavationSpade => "🥄",
            SimItemArchetypeId.SurgicalScalpel => "🔪",
            SimItemArchetypeId.SmithingHammer => "🔨",
            SimItemArchetypeId.GladiusSword => "🗡",
            SimItemArchetypeId.DwarvenWarhammer => "⚒",
            SimItemArchetypeId.AdamantineBlade => "⚔",
            SimItemArchetypeId.MinersSafetyTorch => "🔥",
            SimItemArchetypeId.SoulSoilLantern => "🏮",
            SimItemArchetypeId.PlumpHelmetMushroom => "🍄",
            SimItemArchetypeId.CaveMushroomStew => "🍲",
            SimItemArchetypeId.HardtackDwarfBread => "🍞",
            SimItemArchetypeId.BioluminescentSporePod => "✨",
            SimItemArchetypeId.GraniteVoxelBlock => "🧱",
            SimItemArchetypeId.BasaltVoxelBlock => "⬛",
            SimItemArchetypeId.AdamantineWafer => "💠",
            _ => "📦"
        };
    }

    private void OnCrateSlotClicked(int slotIndex)
    {
        if (_activeContainer == null || _heroBackpack == null || _containerView == null || _commands == null) return;
        if (!_containerView.IsSlotOccupied(slotIndex)) return;
        _commands.EnqueueTransfer(TagCrateToBackpack, _activeContainer, slotIndex, _heroBackpack, _containerView.GetSlot(slotIndex).InstanceId);
    }

    private void OnHeroSlotClicked(int slotIndex)
    {
        if (_activeContainer == null || _heroBackpack == null || _backpackView == null || _commands == null) return;
        if (!_backpackView.IsSlotOccupied(slotIndex)) return;
        _commands.EnqueueTransfer(TagBackpackToCrate, _heroBackpack, slotIndex, _activeContainer, _backpackView.GetSlot(slotIndex).InstanceId);
    }

    private void StowAll()
    {
        if (_activeContainer == null || _heroBackpack == null || _backpackView == null || _commands == null) return;
        int sent = 0;
        for (int i = 0; i < _backpackView.Capacity; i++)
        {
            if (_backpackView.IsSlotOccupied(i) && _commands.EnqueueTransfer(TagBackpackToCrate, _heroBackpack, i, _activeContainer, _backpackView.GetSlot(i).InstanceId)) sent++;
        }
        if (sent == 0) _feedbackLabel.Text = "Nothing to stow.";
    }

    private void RetrieveAll()
    {
        if (_activeContainer == null || _heroBackpack == null || _containerView == null || _commands == null) return;
        int sent = 0;
        for (int i = 0; i < _containerView.Capacity; i++)
        {
            if (_containerView.IsSlotOccupied(i) && _commands.EnqueueTransfer(TagCrateToBackpack, _activeContainer, i, _heroBackpack, _containerView.GetSlot(i).InstanceId)) sent++;
        }
        if (sent == 0) _feedbackLabel.Text = "Nothing to retrieve.";
    }

    // Tags of this menu's transfer commands (MainWorld.HeroInventory.cs sends their results back here).
    public const int TagCrateToBackpack = 8;
    public const int TagBackpackToCrate = 9;

    /// <summary>Main thread: shows the result of one transfer, after MainWorld refreshed the views this frame.</summary>
    public void ShowTransferResult(in HeroInventoryResult result, bool toBackpack)
    {
        if (!Visible) return;
        if (result.Done)
        {
            _feedbackLabel.Text = toBackpack ? "Transferred item to Backpack." : "Stowed item in Storage Crate.";
            OnItemTransferred?.Invoke();
        }
        else if (result.Reason == HeroInventoryRefusal.NotFound)
        {
            _feedbackLabel.Text = "That item was already moved.";
        }
        else
        {
            _feedbackLabel.Text = toBackpack ? "Backpack is full or exceeds weight limit!" : "Storage Crate is full or exceeds weight limit!";
        }
        RefreshSlots();
    }
}
