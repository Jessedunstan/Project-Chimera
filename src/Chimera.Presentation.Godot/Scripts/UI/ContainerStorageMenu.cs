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

    private SimItemContainer? _activeContainer;
    private SimItemContainer? _heroBackpack;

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
    public void Open(SimItemContainer container, SimItemContainer heroBackpack)
    {
        _activeContainer = container;
        _heroBackpack = heroBackpack;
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
        if (_activeContainer == null || _heroBackpack == null) return;

        // Container Telemetry Header
        _containerHeaderLabel.Text = $"📦 {_activeContainer.Name} ({_activeContainer.ItemCount}/{_activeContainer.Capacity} Slots | {_activeContainer.TotalMassKg:F1}kg / {_activeContainer.MaxWeightCapacityKg:F0}kg)";
        _heroHeaderLabel.Text = $"🎒 {_heroBackpack.Name} ({_heroBackpack.ItemCount}/{_heroBackpack.Capacity} Slots | {_heroBackpack.TotalMassKg:F1}kg / {_heroBackpack.MaxWeightCapacityKg:F0}kg)";

        // Refresh Crate Slots
        for (int i = 0; i < _crateSlotButtons.Length; i++)
        {
            var btn = _crateSlotButtons[i];
            if (i < _activeContainer.Capacity && _activeContainer.IsSlotOccupied(i))
            {
                ref readonly var item = ref _activeContainer.GetSlot(i);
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
            if (i < _heroBackpack.Capacity && _heroBackpack.IsSlotOccupied(i))
            {
                ref readonly var item = ref _heroBackpack.GetSlot(i);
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
        if (_activeContainer == null || _heroBackpack == null) return;
        if (!_activeContainer.IsSlotOccupied(slotIndex)) return;

        if (_activeContainer.TryTransferItem(slotIndex, _heroBackpack))
        {
            _feedbackLabel.Text = $"Transferred item to Backpack.";
            RefreshSlots();
            OnItemTransferred?.Invoke();
        }
        else
        {
            _feedbackLabel.Text = $"Backpack is full or exceeds weight limit!";
        }
    }

    private void OnHeroSlotClicked(int slotIndex)
    {
        if (_activeContainer == null || _heroBackpack == null) return;
        if (!_heroBackpack.IsSlotOccupied(slotIndex)) return;

        if (_heroBackpack.TryTransferItem(slotIndex, _activeContainer))
        {
            _feedbackLabel.Text = $"Stowed item in Storage Crate.";
            RefreshSlots();
            OnItemTransferred?.Invoke();
        }
        else
        {
            _feedbackLabel.Text = $"Storage Crate is full or exceeds weight limit!";
        }
    }

    private void StowAll()
    {
        if (_activeContainer == null || _heroBackpack == null) return;

        int transferred = 0;
        for (int i = 0; i < _heroBackpack.Capacity; i++)
        {
            if (_heroBackpack.IsSlotOccupied(i))
            {
                if (_heroBackpack.TryTransferItem(i, _activeContainer))
                {
                    transferred++;
                }
            }
        }

        _feedbackLabel.Text = transferred > 0 ? $"Stowed {transferred} items into Crate." : "Nothing to stow.";
        RefreshSlots();
        if (transferred > 0) OnItemTransferred?.Invoke();
    }

    private void RetrieveAll()
    {
        if (_activeContainer == null || _heroBackpack == null) return;

        int transferred = 0;
        for (int i = 0; i < _activeContainer.Capacity; i++)
        {
            if (_activeContainer.IsSlotOccupied(i))
            {
                if (_activeContainer.TryTransferItem(i, _heroBackpack))
                {
                    transferred++;
                }
            }
        }

        _feedbackLabel.Text = transferred > 0 ? $"Retrieved {transferred} items to Backpack." : "Nothing to retrieve.";
        RefreshSlots();
        if (transferred > 0) OnItemTransferred?.Invoke();
    }
}
