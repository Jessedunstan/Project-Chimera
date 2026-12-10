using System;
using Godot;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Tactile 9-Slot Minecraft-Style Hotbar HUD with Rapid Double-Tap Tier 2 Access.
/// Follows Law VIII (Standard Controls 1-9 & Wheel) and Law X (Pixel-Art Discipline).
/// If a hotbar key (1-9) is tapped once, it selects that slot.
/// If tapped twice quickly (<= 350ms), it toggles to the secondary item in that slot (Hotbar Tier 2).
/// Centered at screen bottom with authentic beveled slot borders, active gold highlight,
/// crisp procedural tool icons, and animated item tooltip banner.
/// </summary>
public partial class TactileHotbarHud : Control
{
    public const int SlotCount = 9;

    public record HotbarItem(string Key, string Name, string Description, string IconKey);

    // Primary Hotbar (Tier 1)
    private readonly HotbarItem[] _primaryItems = new HotbarItem[SlotCount]
    {
        new("pickaxe", "Iron Pickaxe", "Heavy excavation tool; strikes fracture tensors", "pickaxe"),
        new("scalpel", "Surgical Scalpel", "Precision surgical blade; severs unmanaged tissue", "scalpel"),
        new("scanner", "Diagnostic Bio-Scanner", "Scans specimen vitals, DF tissues & morph tensors", "scanner"),
        new("torch", "Miner's Safety Torch", "Airway indicator & high-beam cavern illuminator", "torch"),
        new("feed", "Plump Helmet Nutrient", "Fungal cave crop; dispenses biological food", "feed"),
        new("water_bucket", "Water Bucket", "Contains 1000L pressurized subterranean water", "water_bucket"),
        new("magma_crucible", "Magma Crucible", "Contains boiling basalt lava at 1350K", "magma_crucible"),
        new("granite_block", "Granite Voxel Block", "Solid intrusive igneous rock (4,800 kPa yield)", "granite_block"),
        new("basalt_block", "Basalt Voxel Block", "Volcanic basalt block (6,200 kPa yield)", "basalt_block")
    };

    // Secondary Hotbar (Tier 2 — Accessed via rapid double-tap)
    private readonly HotbarItem[] _secondaryItems = new HotbarItem[SlotCount]
    {
        new("battleaxe", "Steel Battleaxe", "Heavy two-handed war cleaver; fractures bone", "battleaxe"),
        new("crossbow", "Ash Wood Crossbow", "Fires ballistic iron bolts with piercing velocity", "crossbow"),
        new("shield", "Iron-Rimmed Round Shield", "Oak buckler; deflects incoming kinetic strikes", "shield"),
        new("warhammer", "Dwarven Warhammer", "Solid steel bludgeon delivering crushing blunt trauma", "warhammer"),
        new("soul_lantern", "Soul Soil Lantern", "Eerie cyan cold-light lantern burning soul vapour", "soul_lantern"),
        new("plump_helmet", "Plump Helmet Spawn", "Dwarf Fortress cavern mushroom spawn seed", "plump_helmet"),
        new("silt_block", "Muddy Silt Voxel Block", "Nutrient-rich irrigated cave farm substrate", "feed"),
        new("limestone_block", "Limestone Voxel Block", "Sedimentary stone block (3,600 kPa yield)", "granite_block"),
        new("adamantine_wafer", "Adamantine Wafer", "Mythical celestial metal; near-zero mass, infinite yield", "adamantine_wafer")
    };

    private readonly bool[] _slotTier = new bool[SlotCount]; // false = Tier 1 (Primary), true = Tier 2 (Secondary)
    private PanelContainer[] _slotPanels = new PanelContainer[SlotCount];
    private TextureRect[] _iconRects = new TextureRect[SlotCount];
    private Label[] _numLabels = new Label[SlotCount];
    private StyleBoxFlat _inactiveStyle = null!;
    private StyleBoxFlat _activeStyle = null!;

    private Label _tooltipLabel = null!;
    private float _tooltipTimer = 0f;
    private int _activeSlotIndex = 0; // 0-indexed (0..8)

    // Double-tap tracker
    private int _lastPressedSlot = -1;
    private ulong _lastPressTicks = 0;

    public event Action<int, HotbarItem>? OnSlotSelected;

    public int ActiveSlotNumber => _activeSlotIndex + 1;
    public bool IsActiveSlotTier2 => _slotTier[_activeSlotIndex];
    public HotbarItem ActiveItem => _slotTier[_activeSlotIndex] ? _secondaryItems[_activeSlotIndex] : _primaryItems[_activeSlotIndex];
    public HotbarItem GetSlotItem(int index) => (index >= 0 && index < SlotCount) ? (_slotTier[index] ? _secondaryItems[index] : _primaryItems[index]) : _primaryItems[0];
    /// <summary>The item of one tier of a slot (tier 2 is the double-tap item), whichever tier is active.</summary>
    public HotbarItem GetSlotItem(int index, bool tier2) => (index >= 0 && index < SlotCount) ? (tier2 ? _secondaryItems[index] : _primaryItems[index]) : _primaryItems[0];

    public override void _Ready()
    {
        AnchorLeft = 0.5f;
        AnchorRight = 0.5f;
        AnchorTop = 1.0f;
        AnchorBottom = 1.0f;

        float totalW = SlotCount * 52f + (SlotCount - 1) * 4f;
        OffsetLeft = -totalW / 2f;
        OffsetRight = totalW / 2f;
        OffsetTop = -72f;
        OffsetBottom = -16f;

        _inactiveStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.11f, 0.16f, 0.90f),
            BorderWidthBottom = 2, BorderWidthLeft = 2,
            BorderWidthRight = 2, BorderWidthTop = 2,
            BorderColor = new Color(0.18f, 0.24f, 0.35f, 0.85f),
            CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
            CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4
        };

        _activeStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.14f, 0.18f, 0.28f, 0.95f),
            BorderWidthBottom = 3, BorderWidthLeft = 3,
            BorderWidthRight = 3, BorderWidthTop = 3,
            BorderColor = new Color(1.0f, 0.84f, 0.0f, 1.0f), // Bright Gold highlight
            CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
            CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4
        };

        _tooltipLabel = new Label
        {
            Position = new Vector2(0, -32),
            Size = new Vector2(totalW, 26),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = Colors.White
        };
        _tooltipLabel.AddThemeFontSizeOverride("font_size", 13);
        _tooltipLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.95f, 0.75f));
        AddChild(_tooltipLabel);

        var hbox = new HBoxContainer
        {
            Size = new Vector2(totalW, 52),
            Position = Vector2.Zero
        };
        hbox.AddThemeConstantOverride("separation", 4);
        AddChild(hbox);

        for (int i = 0; i < SlotCount; i++)
        {
            int slotIdx = i;
            var panel = new PanelContainer { CustomMinimumSize = new Vector2(52, 52) };
            panel.AddThemeStyleboxOverride("panel", (i == 0) ? _activeStyle : _inactiveStyle);

            var center = new CenterContainer { CustomMinimumSize = new Vector2(52, 52) };
            panel.AddChild(center);

            var item = _primaryItems[i];
            var iconTex = PixelArtToolIconGenerator.GetIcon(item.IconKey);
            var iconRect = new TextureRect
            {
                Texture = iconTex,
                CustomMinimumSize = new Vector2(36, 36),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest
            };
            center.AddChild(iconRect);

            var numLabel = new Label
            {
                Text = (i + 1).ToString(),
                Position = new Vector2(4, 2)
            };
            numLabel.AddThemeFontSizeOverride("font_size", 10);
            numLabel.AddThemeColorOverride("font_color", new Color(0.70f, 0.78f, 0.88f));
            panel.AddChild(numLabel);

            panel.GuiInput += (ev) =>
            {
                if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
                {
                    SelectSlot(slotIdx);
                }
            };

            _slotPanels[i] = panel;
            _iconRects[i] = iconRect;
            _numLabels[i] = numLabel;
            hbox.AddChild(panel);
        }

        UpdateTooltip();
    }

    public override void _Process(double delta)
    {
        if (_tooltipTimer > 0f)
        {
            _tooltipTimer -= (float)delta;
            if (_tooltipTimer <= 0.8f)
            {
                float alpha = Mathf.Clamp(_tooltipTimer / 0.8f, 0f, 1f);
                _tooltipLabel.Modulate = new Color(1f, 1f, 1f, alpha);
            }
        }
    }

    /// <summary>
    /// Selects a slot. If the slot is double-tapped within 350ms, toggles between Tier 1 and Tier 2.
    /// </summary>
    public void SelectSlot(int index)
    {
        if (index < 0 || index >= SlotCount) return;

        ulong now = Time.GetTicksMsec();
        bool isDoubleTap = (index == _lastPressedSlot) && ((now - _lastPressTicks) <= 350);
        _lastPressedSlot = index;
        _lastPressTicks = now;

        if (isDoubleTap)
        {
            // Rapid double-tap toggles between Primary (Tier 1) and Secondary (Tier 2) item!
            _slotTier[index] = !_slotTier[index];
            UpdateSlotDisplay(index);
        }
        else if (index != _activeSlotIndex)
        {
            _slotPanels[_activeSlotIndex].AddThemeStyleboxOverride("panel", _inactiveStyle);
            _activeSlotIndex = index;
            _slotPanels[_activeSlotIndex].AddThemeStyleboxOverride("panel", _activeStyle);
        }

        UpdateTooltip();
        OnSlotSelected?.Invoke(_activeSlotIndex + 1, ActiveItem);
    }

    public void CycleSlot(int delta)
    {
        int next = (_activeSlotIndex + delta) % SlotCount;
        if (next < 0) next += SlotCount;
        SelectSlot(next);
    }

    public void SetSlotItem(int slotIndex, string key, string name, string description, string iconKey, bool isTier2 = false)
    {
        if (slotIndex < 0 || slotIndex >= SlotCount) return;

        var newItem = new HotbarItem(key, name, description, iconKey);
        if (isTier2)
        {
            _secondaryItems[slotIndex] = newItem;
        }
        else
        {
            _primaryItems[slotIndex] = newItem;
        }

        UpdateSlotDisplay(slotIndex);

        if (slotIndex == _activeSlotIndex)
        {
            UpdateTooltip();
            OnSlotSelected?.Invoke(_activeSlotIndex + 1, ActiveItem);
        }
    }

    private void UpdateSlotDisplay(int index)
    {
        var item = _slotTier[index] ? _secondaryItems[index] : _primaryItems[index];
        if (_iconRects[index] != null)
        {
            _iconRects[index].Texture = PixelArtToolIconGenerator.GetIcon(item.IconKey);
        }
        if (_numLabels[index] != null)
        {
            string tierSuffix = _slotTier[index] ? "ᵇ" : "";
            _numLabels[index].Text = $"{(index + 1)}{tierSuffix}";
            _numLabels[index].AddThemeColorOverride("font_color", _slotTier[index] ? new Color(0.2f, 0.95f, 1.0f) : new Color(0.70f, 0.78f, 0.88f));
        }
    }

    private void UpdateTooltip()
    {
        var item = ActiveItem;
        string tierLabel = _slotTier[_activeSlotIndex] ? " [Tier 2 — Secondary]" : "";
        _tooltipLabel.Text = $"[{_activeSlotIndex + 1}{(_slotTier[_activeSlotIndex] ? "B" : "")}]{tierLabel} {item.Name} — {item.Description}";
        _tooltipLabel.Modulate = Colors.White;
        _tooltipTimer = 3.5f;
    }
}
