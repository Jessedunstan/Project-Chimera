using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Minecraft Java-style Creative Mode Inventory Menu.
/// Dynamically categorizes and presents all materials registered in <see cref="MaterialRegistry"/>
/// with real-time text searching, category filtering, color swatch previews, and instant hotbar slot equipping.
/// Adheres strictly to the Nuanced Zero-Hardcoding Mandate by deriving all items from core simulation registries.
/// </summary>
public partial class CreativeInventoryMenu : Control
{
    public event Action<MaterialId>? OnMaterialSelected;
    public event Action? OnMenuClosed;

    private LineEdit _searchBar = null!;
    private GridContainer _itemGrid = null!;
    private Label _itemDetailsLabel = null!;
    private HBoxContainer _categoryBar = null!;
    private HBoxContainer _hotbarPreview = null!;

    private string _activeCategoryFilter = "All";
    private string _searchQuery = "";
    private MaterialId _hoveredMaterial = MaterialId.None;

    public bool IsOpen => Visible;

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
            Color = new GColor(0.04f, 0.05f, 0.08f, 0.85f),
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
            BgColor = new GColor(0.12f, 0.15f, 0.20f, 0.98f),
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 24,
            ContentMarginRight = 24,
            ContentMarginTop = 20,
            ContentMarginBottom = 20,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderColor = new GColor(0.28f, 0.52f, 0.88f, 0.9f)
        };
        mainPanel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(mainPanel);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 10);
        mainPanel.AddChild(vbox);

        // Header Title Row
        var headerRow = new HBoxContainer();
        var title = new Label
        {
            Text = "CREATIVE INVENTORY (UNLIMITED PALETTE)",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        title.AddThemeFontSizeOverride("font_size", 18);
        title.AddThemeColorOverride("font_color", new GColor(0.9f, 0.95f, 1.0f));
        headerRow.AddChild(title);

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        headerRow.AddChild(spacer);

        var closeBtn = new Button { Text = " ✕ Close [E/Esc] " };
        closeBtn.Pressed += Close;
        headerRow.AddChild(closeBtn);
        vbox.AddChild(headerRow);

        // Search Bar & Filter Row
        var filterRow = new HBoxContainer();
        _searchBar = new LineEdit
        {
            PlaceholderText = "🔍 Search material, rock, ore or soil...",
            CustomMinimumSize = new Vector2(320, 32),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _searchBar.TextChanged += (text) =>
        {
            _searchQuery = text.Trim();
            RefreshGrid();
        };
        filterRow.AddChild(_searchBar);
        vbox.AddChild(filterRow);

        // Category Tab Buttons
        _categoryBar = new HBoxContainer();
        _categoryBar.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(_categoryBar);

        string[] categories = { "All", "Rocks", "Soils", "Metals & Ores", "Wood & Flora", "Fluids" };
        foreach (var cat in categories)
        {
            var catBtn = new Button { Text = cat };
            catBtn.Pressed += () =>
            {
                _activeCategoryFilter = cat;
                RefreshGrid();
            };
            _categoryBar.AddChild(catBtn);
        }

        var separator = new HSeparator();
        vbox.AddChild(separator);

        // Scrollable Grid Area
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(640, 320),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        vbox.AddChild(scroll);

        _itemGrid = new GridContainer
        {
            Columns = 8,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _itemGrid.AddThemeConstantOverride("h_separation", 8);
        _itemGrid.AddThemeConstantOverride("v_separation", 8);
        scroll.AddChild(_itemGrid);

        // Material Info & Details Bar
        _itemDetailsLabel = new Label
        {
            Text = "Hover over any item to inspect continuous physical properties (Density, Yield Tensors, Melting Point). Click to equip into active Hotbar slot.",
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _itemDetailsLabel.AddThemeFontSizeOverride("font_size", 12);
        _itemDetailsLabel.AddThemeColorOverride("font_color", new GColor(0.7f, 0.85f, 1.0f));
        vbox.AddChild(_itemDetailsLabel);

        // Hotbar Synchronizer Strip
        var hotbarHeader = new Label { Text = "Current Hotbar (Slots 1-8):" };
        hotbarHeader.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(hotbarHeader);

        _hotbarPreview = new HBoxContainer();
        _hotbarPreview.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(_hotbarPreview);

        RefreshGrid();
    }

    public void Open()
    {
        Visible = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _searchBar.GrabFocus();
        RefreshGrid();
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

    public void RefreshGrid()
    {
        // Clear previous buttons
        foreach (var child in _itemGrid.GetChildren())
        {
            child.QueueFree();
        }

        var allMaterials = MaterialRegistry.AllMaterials;
        for (int i = 0; i < allMaterials.Count; i++)
        {
            var props = allMaterials[i];
            if (props.Id == MaterialId.None) continue;

            string name = MaterialRegistry.GetMaterialName(props.Id);

            // Apply category filter
            if (!MatchesCategory(props.Category, _activeCategoryFilter))
            {
                continue;
            }

            // Apply search query
            if (!string.IsNullOrWhiteSpace(_searchQuery) &&
                !name.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) &&
                !props.Category.ToString().Contains(_searchQuery, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var btn = CreateMaterialButton(props, name);
            _itemGrid.AddChild(btn);
        }
    }

    private Button CreateMaterialButton(RawMaterialProperties props, string name)
    {
        var col = VoxelColorPalette.GetBaseColor(props.Id);
        var gColor = new GColor(col.X, col.Y, col.Z);

        var btn = new Button
        {
            CustomMinimumSize = new Vector2(72, 60),
            Text = name.Length > 9 ? name.Substring(0, 8) + ".." : name,
            TooltipText = $"{name}\nCategory: {props.Category}\nDensity: {props.SolidDensity:N0} kg/m³\nShear Yield: {props.ShearYield:N0} kPa\nMelting: {props.MeltingPointK:N0} K",
            ClipText = true
        };

        var style = new StyleBoxFlat
        {
            BgColor = new GColor(gColor.R * 0.45f, gColor.G * 0.45f, gColor.B * 0.45f, 0.95f),
            BorderColor = gColor,
            BorderWidthBottom = 2,
            BorderWidthTop = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4
        };
        btn.AddThemeStyleboxOverride("normal", style);

        btn.MouseEntered += () =>
        {
            _hoveredMaterial = props.Id;
            _itemDetailsLabel.Text = $"[{name}] | Category: {props.Category} | Density: {props.SolidDensity:N0} kg/m³ | Shear Yield: {props.ShearYield:N0} kPa | Melting: {props.MeltingPointK:N0} K | Max Edge: {props.MaxEdge:N0}";
        };

        btn.Pressed += () =>
        {
            OnMaterialSelected?.Invoke(props.Id);
            _itemDetailsLabel.Text = $"Equipped [{name}] into active hotbar slot!";
        };

        return btn;
    }

    private static bool MatchesCategory(MaterialCategory cat, string filter)
    {
        return filter switch
        {
            "All" => true,
            "Rocks" => cat is MaterialCategory.SedimentaryRock or MaterialCategory.MetamorphicRock
                           or MaterialCategory.IgneousExtrusiveRock or MaterialCategory.IgneousIntrusiveRock,
            "Soils" => cat == MaterialCategory.Soil,
            "Metals & Ores" => cat is MaterialCategory.Metal or MaterialCategory.Ore or MaterialCategory.Gem,
            "Wood & Flora" => cat == MaterialCategory.Organic,
            "Fluids" => cat is MaterialCategory.Liquid or MaterialCategory.Gas,
            _ => true
        };
    }
}
