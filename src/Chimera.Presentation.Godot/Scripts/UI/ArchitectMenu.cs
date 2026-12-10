using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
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
/// Dwarf Fortress &amp; RimWorld Hybrid Architect Dock.
/// Positioned along the bottom of the screen in Commander Orbit mode.
/// Provides categorized construction, mining designations, workshop layout, and zone planning.
/// All building items dynamically derive from <see cref="MaterialRegistry"/> and simulation contracts.
/// </summary>
public partial class ArchitectMenu : Control
{
    public event Action<ArchitectSelection>? OnSelectionChanged;

    private HBoxContainer _categoryBar = null!;
    private PanelContainer _subPalettePanel = null!;
    private HBoxContainer _subPaletteContainer = null!;
    private Label _activeSelectionLabel = null!;

    private ArchitectCategory _activeCategory = ArchitectCategory.None;
    private ArchitectSelection _currentSelection = new("None", ArchitectCategory.None, MaterialId.None);

    public ArchitectSelection CurrentSelection => _currentSelection;

    public override void _Ready()
    {
        BuildInterface();
    }

    private void BuildInterface()
    {
        AnchorRight = 1.0f;
        AnchorBottom = 1.0f;
        MouseFilter = MouseFilterEnum.Ignore; // Let clicks outside buttons pass to 3D world raycast

        // Dock container. It sits below the top status bar: the bottom band belongs to the Command Chat log
        // and the Hero hotbar, which covered the dock buttons when the dock was at the bottom.
        var bottomDock = new VBoxContainer
        {
            AnchorRight = 1.0f,
            OffsetTop = 84,
            OffsetBottom = 214,
            OffsetLeft = 150,
            OffsetRight = -180,
            MouseFilter = MouseFilterEnum.Ignore
        };
        bottomDock.AddThemeConstantOverride("separation", 6);
        AddChild(bottomDock);

        // Active Selection Feedback Label
        _activeSelectionLabel = new Label
        {
            Text = "Architect Mode: None | Click a category below to build or designate in Commander Mode",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _activeSelectionLabel.AddThemeFontSizeOverride("font_size", 12);
        _activeSelectionLabel.AddThemeColorOverride("font_color", new GColor(0.85f, 0.92f, 1.0f));
        bottomDock.AddChild(_activeSelectionLabel);

        // Sub-Palette Floating Bar (Slides up when a category is selected)
        _subPalettePanel = new PanelContainer
        {
            Visible = false
        };
        var subStyle = new StyleBoxFlat
        {
            BgColor = new GColor(0.08f, 0.11f, 0.16f, 0.95f),
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
            BorderColor = new GColor(0.35f, 0.55f, 0.85f, 0.8f),
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1
        };
        _subPalettePanel.AddThemeStyleboxOverride("panel", subStyle);
        bottomDock.AddChild(_subPalettePanel);

        var subScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(400, 48),
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        _subPalettePanel.AddChild(subScroll);

        _subPaletteContainer = new HBoxContainer();
        _subPaletteContainer.AddThemeConstantOverride("separation", 8);
        subScroll.AddChild(_subPaletteContainer);

        // Main Category Navigation Dock (DF & RimWorld Hybrid)
        var dockPanel = new PanelContainer();
        var dockStyle = new StyleBoxFlat
        {
            BgColor = new GColor(0.06f, 0.08f, 0.12f, 0.95f),
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
            BorderColor = new GColor(0.25f, 0.40f, 0.65f, 0.9f),
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2
        };
        dockPanel.AddThemeStyleboxOverride("panel", dockStyle);
        dockPanel.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        bottomDock.AddChild(dockPanel);
        // Order from the top: categories, sub-palette, active selection label.
        bottomDock.MoveChild(dockPanel, 0);
        bottomDock.MoveChild(_activeSelectionLabel, -1);

        _categoryBar = new HBoxContainer();
        _categoryBar.AddThemeConstantOverride("separation", 10);
        dockPanel.AddChild(_categoryBar);

        AddCategoryButton("⛏ [Orders]", ArchitectCategory.Orders);
        AddCategoryButton("🧱 [Structure]", ArchitectCategory.Structure);
        AddCategoryButton("⚙ [Production]", ArchitectCategory.Production);
        AddCategoryButton("📦 [Zones]", ArchitectCategory.Zones);
        AddCategoryButton("🛡 [Security]", ArchitectCategory.Security);
        AddCategoryButton("📐 [Blueprints]", ArchitectCategory.Blueprints);

        var clearBtn = new Button { Text = "✕ Clear Tool" };
        clearBtn.Pressed += ClearSelection;
        _categoryBar.AddChild(clearBtn);
    }

    private void AddCategoryButton(string text, ArchitectCategory category)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(110, 36)
        };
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
        _activeSelectionLabel.Text = "Architect Mode: None | Click a category below to build or designate in Commander Mode";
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
