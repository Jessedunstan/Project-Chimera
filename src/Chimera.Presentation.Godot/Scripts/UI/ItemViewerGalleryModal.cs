using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Presentation.Godot.Voxel;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Universal Creative Inventory, 3D Micro-Voxel Item Viewer & Architectural Blueprint Studio.
/// Ergonomic design with real-time text search, multi-metric sorting (Name, Mass, Sharpness, Yield, Provenance),
/// category filtering, 3D turntable turntable inspection, and a dedicated Commander Mode Blueprints section.
/// Adheres strictly to Law IV (Voxel Primacy), Law IX (Causal Grounding), and Law X (Discrete Micro-Voxels).
/// </summary>
public partial class ItemViewerGalleryModal : Control
{
    public enum ActiveSection { Items, Blueprints }
    public enum SortMode { NameAsc, NameDesc, MassDesc, MassAsc, SharpnessDesc, YieldDesc, Provenance }

    // Navigation & Section Tabs
    private ActiveSection _currentSection = ActiveSection.Items;
    private Button _itemsTabBtn = null!;
    private Button _blueprintsTabBtn = null!;
    private LineEdit _searchBar = null!;
    private OptionButton _sortDropdown = null!;
    private Label _countLabel = null!;

    // Containers
    private VBoxContainer _filterPillContainer = null!;
    private VBoxContainer _itemListContainer = null!;
    private SubViewport _subViewport = null!;
    private Node3D _modelPivot = null!;
    private MeshInstance3D _displayMeshInstance = null!;
    private Camera3D _viewerCamera = null!;
    private MeshInstance3D _pedestalInstance = null!;
    private Node3D _firstPersonArmRig = null!;

    public enum ViewerCameraMode
    {
        PedestalOrbit,
        FirstPersonViewmodel,
        ArchitecturalPlan
    }

    private ViewerCameraMode _viewerCameraMode = ViewerCameraMode.PedestalOrbit;
    private Button _swapViewBtn = null!;
    private Label _statusToastLabel = null!;
    private bool _isStandaloneMode = false;

    // Right Dossier Telemetry
    private Label _itemNameLabel = null!;
    private Label _categoryLabel = null!;
    private Label _materialLabel = null!;
    private Label _massLabel = null!;
    private Label _sharpnessLabel = null!;
    private Label _yieldLabel = null!;
    private RichTextLabel _descriptionLabel = null!;
    private Button _primaryActionButton = null!;

    // Filter & Sorting State
    private string _searchQuery = "";
    private SortMode _currentSort = SortMode.NameAsc;
    private MicroVoxelItemCatalog.ItemCategory? _filterCategory = null;
    private string _filterBlueprintCategory = "All";

    // Selected Entities
    private MicroVoxelItemCatalog.ItemDefinition? _selectedItem;
    private StructureBlueprint? _selectedBlueprint;

    // 3D Turntable State
    private bool _isDragging = false;
    private Vector2 _lastMousePos;
    private float _modelYaw = 0.45f;
    private float _modelPitch = 0.20f;
    private float _cameraDist = 0.45f;
    private bool _autoRotate = true;

    // Events
    public event Action<MicroVoxelItemCatalog.ItemDefinition>? OnItemEquipped;
    public event Action<StructureBlueprint>? OnBlueprintSelected;
    public event Action? OnViewSwapRequested;
    public event Action? OnGalleryClosed;

    public bool IsModalOpen => Visible;
    public MicroVoxelItemCatalog.ItemDefinition? SelectedItem => _selectedItem;
    public StructureBlueprint? SelectedBlueprint => _selectedBlueprint;
    public ActiveSection CurrentSection => _currentSection;
    public void SetStandaloneMode(bool standalone) => _isStandaloneMode = standalone;

    public override void _Ready()
    {
        AnchorLeft = 0; AnchorRight = 1;
        AnchorTop = 0; AnchorBottom = 1;
        Visible = false;

        // Dark modal semi-transparent backdrop
        var scrim = new ColorRect
        {
            Color = new Color(0.04f, 0.06f, 0.09f, 0.90f),
            AnchorLeft = 0, AnchorRight = 1,
            AnchorTop = 0, AnchorBottom = 1
        };
        AddChild(scrim);

        // Maximized Edge-to-Edge Studio Panel (Fills window cleanly with subtle bezel margin)
        var modalPanel = new PanelContainer
        {
            AnchorLeft = 0,
            AnchorRight = 1,
            AnchorTop = 0,
            AnchorBottom = 1,
            OffsetLeft = 14,
            OffsetTop = 14,
            OffsetRight = -14,
            OffsetBottom = -14,
            GrowHorizontal = GrowDirection.Both,
            GrowVertical = GrowDirection.Both,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var modalStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.12f, 0.98f),
            BorderWidthBottom = 2, BorderWidthLeft = 2,
            BorderWidthRight = 2, BorderWidthTop = 2,
            BorderColor = new Color(0.25f, 0.55f, 0.95f, 0.90f),
            CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8,
            ContentMarginLeft = 16, ContentMarginRight = 16,
            ContentMarginTop = 14, ContentMarginBottom = 14
        };
        modalPanel.AddThemeStyleboxOverride("panel", modalStyle);
        AddChild(modalPanel);

        var mainVBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        mainVBox.AddThemeConstantOverride("separation", 8);
        modalPanel.AddChild(mainVBox);

        // =====================================================================
        // TOP HEADER ROW: TITLE, TABS & CLOSE BUTTON
        // =====================================================================
        var topHeaderRow = new HBoxContainer();
        topHeaderRow.AddThemeConstantOverride("separation", 12);
        mainVBox.AddChild(topHeaderRow);

        var titleLabel = new Label
        {
            Text = "🏛️ EXPEDITION INVENTORY & ARCHITECTURAL STUDIO",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 17);
        titleLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.30f));
        topHeaderRow.AddChild(titleLabel);

        // Section Switcher Tabs
        var tabHBox = new HBoxContainer();
        tabHBox.AddThemeConstantOverride("separation", 4);
        topHeaderRow.AddChild(tabHBox);

        _itemsTabBtn = new Button { Text = "🎒 ALL ITEMS & ARTIFACTS", CustomMinimumSize = new Vector2(190, 32) };
        _itemsTabBtn.AddThemeFontSizeOverride("font_size", 12);
        _itemsTabBtn.Pressed += () => SwitchSection(ActiveSection.Items);
        tabHBox.AddChild(_itemsTabBtn);

        _blueprintsTabBtn = new Button { Text = "📐 BLUEPRINTS (COMMANDER)", CustomMinimumSize = new Vector2(210, 32) };
        _blueprintsTabBtn.AddThemeFontSizeOverride("font_size", 12);
        _blueprintsTabBtn.Pressed += () => SwitchSection(ActiveSection.Blueprints);
        tabHBox.AddChild(_blueprintsTabBtn);

        var closeBtn = new Button { Text = "✕ Close [I/Esc]", CustomMinimumSize = new Vector2(120, 32) };
        closeBtn.Pressed += CloseModal;
        topHeaderRow.AddChild(closeBtn);

        var sepHeader = new HSeparator();
        mainVBox.AddChild(sepHeader);

        // =====================================================================
        // SEARCH, SORT & ERGONOMIC FILTER BAR
        // =====================================================================
        var controlsRow = new HBoxContainer();
        controlsRow.AddThemeConstantOverride("separation", 10);
        mainVBox.AddChild(controlsRow);

        _searchBar = new LineEdit
        {
            PlaceholderText = "🔍 Search items, blueprints, materials, or DF lore...",
            CustomMinimumSize = new Vector2(360, 32),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            ClearButtonEnabled = true
        };
        _searchBar.TextChanged += (txt) =>
        {
            _searchQuery = txt.Trim();
            RefreshList();
        };
        controlsRow.AddChild(_searchBar);

        var sortLabel = new Label { Text = "Sort By:" };
        sortLabel.AddThemeFontSizeOverride("font_size", 12);
        sortLabel.AddThemeColorOverride("font_color", new Color(0.7f, 0.8f, 0.95f));
        controlsRow.AddChild(sortLabel);

        _sortDropdown = new OptionButton { CustomMinimumSize = new Vector2(210, 32) };
        _sortDropdown.AddItem("Name (A → Z)", (int)SortMode.NameAsc);
        _sortDropdown.AddItem("Name (Z → A)", (int)SortMode.NameDesc);
        _sortDropdown.AddItem("Mass (Heaviest First)", (int)SortMode.MassDesc);
        _sortDropdown.AddItem("Mass (Lightest First)", (int)SortMode.MassAsc);
        _sortDropdown.AddItem("Sharpness (Razor First)", (int)SortMode.SharpnessDesc);
        _sortDropdown.AddItem("Yield / Toughness (Max)", (int)SortMode.YieldDesc);
        _sortDropdown.AddItem("Provenance (DF / MC / RW)", (int)SortMode.Provenance);
        _sortDropdown.ItemSelected += (idx) =>
        {
            _currentSort = (SortMode)_sortDropdown.GetItemId((int)idx);
            RefreshList();
        };
        controlsRow.AddChild(_sortDropdown);

        _countLabel = new Label { Text = "Showing: 0" };
        _countLabel.AddThemeFontSizeOverride("font_size", 12);
        _countLabel.AddThemeColorOverride("font_color", new Color(0.55f, 0.70f, 0.90f));
        controlsRow.AddChild(_countLabel);

        // =====================================================================
        // MAIN 3-COLUMN WORKSPACE
        // =====================================================================
        var contentHBox = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        contentHBox.AddThemeConstantOverride("separation", 14);
        mainVBox.AddChild(contentHBox);

        // COLUMN 1: CATEGORY FILTER & SCROLLABLE ITEM/BLUEPRINT LIST
        var leftCol = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(360, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        leftCol.AddThemeConstantOverride("separation", 6);
        contentHBox.AddChild(leftCol);

        _filterPillContainer = new VBoxContainer();
        _filterPillContainer.AddThemeConstantOverride("separation", 3);
        leftCol.AddChild(_filterPillContainer);

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        leftCol.AddChild(scroll);

        _itemListContainer = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _itemListContainer.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_itemListContainer);

        // COLUMN 2: 3D INTERACTIVE TURNTABLE VIEWPORT (Expanded to fill center)
        var centerCol = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(400, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        centerCol.AddThemeConstantOverride("separation", 6);
        contentHBox.AddChild(centerCol);

        var viewportCard = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var vpStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.04f, 0.05f, 0.08f, 1.0f),
            BorderWidthBottom = 2, BorderWidthLeft = 2,
            BorderWidthRight = 2, BorderWidthTop = 2,
            BorderColor = new Color(0.18f, 0.28f, 0.42f, 0.9f),
            CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6
        };
        viewportCard.AddThemeStyleboxOverride("panel", vpStyle);
        centerCol.AddChild(viewportCard);

        var vpContainer = new SubViewportContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Stretch = true
        };
        viewportCard.AddChild(vpContainer);

        _subViewport = new SubViewport
        {
            Size = new Vector2I(800, 600),
            OwnWorld3D = true,
            TransparentBg = false
        };
        vpContainer.AddChild(_subViewport);

        Setup3DViewerScene();
        vpContainer.GuiInput += OnViewportGuiInput;

        var hintLabel = new Label
        {
            Text = "🖱️ Drag: Orbit Turntable | Wheel: Zoom | [V]: Swap View (Pedestal <-> First-Person Hand)",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        hintLabel.AddThemeFontSizeOverride("font_size", 11);
        hintLabel.AddThemeColorOverride("font_color", new Color(0.65f, 0.75f, 0.88f));
        centerCol.AddChild(hintLabel);

        // COLUMN 3: TELEMETRY DOSSIER & ACTION
        var rightCol = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(350, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        rightCol.AddThemeConstantOverride("separation", 6);
        contentHBox.AddChild(rightCol);

        var dossierCard = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        var dosStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.12f, 0.95f),
            BorderWidthBottom = 1, BorderWidthLeft = 1,
            BorderWidthRight = 1, BorderWidthTop = 1,
            BorderColor = new Color(0.20f, 0.30f, 0.45f, 0.8f),
            CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6,
            ContentMarginLeft = 12, ContentMarginRight = 12,
            ContentMarginTop = 12, ContentMarginBottom = 12
        };
        dossierCard.AddThemeStyleboxOverride("panel", dosStyle);
        rightCol.AddChild(dossierCard);

        var dosVBox = new VBoxContainer();
        dosVBox.AddThemeConstantOverride("separation", 5);
        dossierCard.AddChild(dosVBox);

        _itemNameLabel = new Label { Text = "Select Entry", AutowrapMode = TextServer.AutowrapMode.Word };
        _itemNameLabel.AddThemeFontSizeOverride("font_size", 15);
        _itemNameLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.92f, 0.65f));
        dosVBox.AddChild(_itemNameLabel);

        _categoryLabel = new Label { Text = "Category: ---" };
        _categoryLabel.AddThemeFontSizeOverride("font_size", 12);
        _categoryLabel.AddThemeColorOverride("font_color", new Color(0.35f, 0.85f, 0.95f));
        dosVBox.AddChild(_categoryLabel);

        var sepD1 = new HSeparator();
        dosVBox.AddChild(sepD1);

        _materialLabel = new Label { Text = "DF Material: ---" };
        _materialLabel.AddThemeFontSizeOverride("font_size", 11);
        dosVBox.AddChild(_materialLabel);

        _massLabel = new Label { Text = "Physical Mass: ---" };
        _massLabel.AddThemeFontSizeOverride("font_size", 11);
        dosVBox.AddChild(_massLabel);

        _sharpnessLabel = new Label { Text = "Sharpness & Area: ---" };
        _sharpnessLabel.AddThemeFontSizeOverride("font_size", 11);
        dosVBox.AddChild(_sharpnessLabel);

        _yieldLabel = new Label { Text = "Yield Shear Stress: ---" };
        _yieldLabel.AddThemeFontSizeOverride("font_size", 11);
        dosVBox.AddChild(_yieldLabel);

        var sepD2 = new HSeparator();
        dosVBox.AddChild(sepD2);

        _descriptionLabel = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Text = "Inspect discrete micro-voxel topology."
        };
        _descriptionLabel.AddThemeFontSizeOverride("normal_font_size", 11);
        dosVBox.AddChild(_descriptionLabel);

        _statusToastLabel = new Label
        {
            Text = "",
            AutowrapMode = TextServer.AutowrapMode.Word,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _statusToastLabel.AddThemeFontSizeOverride("font_size", 11);
        _statusToastLabel.AddThemeColorOverride("font_color", new Color(0.2f, 0.95f, 0.55f));
        rightCol.AddChild(_statusToastLabel);

        _primaryActionButton = new Button
        {
            Text = "⚔️ EQUIP TO ACTIVE HAND",
            CustomMinimumSize = new Vector2(280, 38)
        };
        _primaryActionButton.AddThemeFontSizeOverride("font_size", 13);
        _primaryActionButton.AddThemeColorOverride("font_color", new Color(0.2f, 0.95f, 0.55f));
        _primaryActionButton.Pressed += OnPrimaryActionClicked;
        rightCol.AddChild(_primaryActionButton);

        _swapViewBtn = new Button
        {
            Text = "👁️ VIEW: [PEDESTAL ORBIT] (V / F5)",
            CustomMinimumSize = new Vector2(280, 34)
        };
        _swapViewBtn.AddThemeFontSizeOverride("font_size", 11);
        _swapViewBtn.Pressed += ToggleViewerCameraMode;
        rightCol.AddChild(_swapViewBtn);

        // Initial setup
        SwitchSection(ActiveSection.Items);
    }

    public void SwitchSection(ActiveSection section)
    {
        _currentSection = section;

        if (_currentSection == ActiveSection.Items)
        {
            _itemsTabBtn.AddThemeColorOverride("font_color", new Color(1.0f, 0.9f, 0.2f));
            _blueprintsTabBtn.AddThemeColorOverride("font_color", new Color(0.6f, 0.7f, 0.8f));
            _sortDropdown.Visible = true;
            BuildItemFilterPills();
            RefreshList();
            if (_selectedItem == null && MicroVoxelItemCatalog.AllItems.Count > 0)
            {
                SelectItem(MicroVoxelItemCatalog.AllItems[0]);
            }
        }
        else
        {
            _itemsTabBtn.AddThemeColorOverride("font_color", new Color(0.6f, 0.7f, 0.8f));
            _blueprintsTabBtn.AddThemeColorOverride("font_color", new Color(0.0f, 0.9f, 1.0f));
            _sortDropdown.Visible = false;
            BuildBlueprintFilterPills();
            RefreshList();
            if (_selectedBlueprint == null && BlueprintCatalog.AllBlueprints.Count > 0)
            {
                SelectBlueprint(BlueprintCatalog.AllBlueprints[0]);
            }
        }
    }

    private void BuildItemFilterPills()
    {
        foreach (var c in _filterPillContainer.GetChildren()) c.QueueFree();

        var row1 = new HBoxContainer(); row1.AddThemeConstantOverride("separation", 3);
        _filterPillContainer.AddChild(row1);
        CreateFilterBtn(row1, "All", null);
        CreateFilterBtn(row1, "Tools", MicroVoxelItemCatalog.ItemCategory.Tools);
        CreateFilterBtn(row1, "Weapons", MicroVoxelItemCatalog.ItemCategory.Weapons);
        CreateFilterBtn(row1, "Mech", MicroVoxelItemCatalog.ItemCategory.Engineering);

        var row2 = new HBoxContainer(); row2.AddThemeConstantOverride("separation", 3);
        _filterPillContainer.AddChild(row2);
        CreateFilterBtn(row2, "Bionics", MicroVoxelItemCatalog.ItemCategory.Prosthetics);
        CreateFilterBtn(row2, "Alchemy", MicroVoxelItemCatalog.ItemCategory.Alchemy);
        CreateFilterBtn(row2, "Organics", MicroVoxelItemCatalog.ItemCategory.Organics);
        CreateFilterBtn(row2, "Blocks", MicroVoxelItemCatalog.ItemCategory.Blocks);
    }

    private void BuildBlueprintFilterPills()
    {
        foreach (var c in _filterPillContainer.GetChildren()) c.QueueFree();

        var row1 = new HBoxContainer(); row1.AddThemeConstantOverride("separation", 3);
        _filterPillContainer.AddChild(row1);
        CreateBpFilterBtn(row1, "All", "All");
        CreateBpFilterBtn(row1, "Civilian", "Civilian & Social");
        CreateBpFilterBtn(row1, "Agri", "Agriculture & Sustenance");

        var row2 = new HBoxContainer(); row2.AddThemeConstantOverride("separation", 3);
        _filterPillContainer.AddChild(row2);
        CreateBpFilterBtn(row2, "Hydraulics", "Hydraulics & Engineering");
        CreateBpFilterBtn(row2, "Industry", "Industry & Metallurgy");
        CreateBpFilterBtn(row2, "Military", "Defense & Military");
    }

    private void CreateFilterBtn(HBoxContainer parent, string title, MicroVoxelItemCatalog.ItemCategory? category)
    {
        var btn = new Button { Text = title, CustomMinimumSize = new Vector2(48, 24) };
        btn.AddThemeFontSizeOverride("font_size", 11);
        btn.Pressed += () =>
        {
            _filterCategory = category;
            RefreshList();
        };
        parent.AddChild(btn);
    }

    private void CreateBpFilterBtn(HBoxContainer parent, string title, string category)
    {
        var btn = new Button { Text = title, CustomMinimumSize = new Vector2(52, 24) };
        btn.AddThemeFontSizeOverride("font_size", 11);
        btn.Pressed += () =>
        {
            _filterBlueprintCategory = category;
            RefreshList();
        };
        parent.AddChild(btn);
    }

    public void RefreshList()
    {
        foreach (var child in _itemListContainer.GetChildren()) child.QueueFree();

        if (_currentSection == ActiveSection.Items)
        {
            PopulateItems();
        }
        else
        {
            PopulateBlueprints();
        }
    }

    private void PopulateItems()
    {
        IEnumerable<MicroVoxelItemCatalog.ItemDefinition> query = MicroVoxelItemCatalog.AllItems;

        // 1. Text Search Filter
        if (!string.IsNullOrEmpty(_searchQuery))
        {
            query = query.Where(i =>
                i.DisplayName.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
                i.Key.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
                i.Description.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
                i.Provenance.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
                i.Material.ToString().Contains(_searchQuery, StringComparison.OrdinalIgnoreCase));
        }

        // 2. Category Filter
        if (_filterCategory.HasValue)
        {
            query = query.Where(i => i.Category == _filterCategory.Value);
        }

        // 3. Sorting
        query = _currentSort switch
        {
            SortMode.NameAsc => query.OrderBy(i => i.DisplayName),
            SortMode.NameDesc => query.OrderByDescending(i => i.DisplayName),
            SortMode.MassDesc => query.OrderByDescending(i => i.MassKg),
            SortMode.MassAsc => query.OrderBy(i => i.MassKg),
            SortMode.SharpnessDesc => query.OrderByDescending(i => i.Sharpness),
            SortMode.YieldDesc => query.OrderByDescending(i => i.YieldKpa),
            SortMode.Provenance => query.OrderBy(i => i.Provenance).ThenBy(i => i.DisplayName),
            _ => query
        };

        var list = query.ToList();
        _countLabel.Text = $"Showing: {list.Count} / {MicroVoxelItemCatalog.AllItems.Count} Items";

        foreach (var item in list)
        {
            _itemListContainer.AddChild(CreateItemCard(item));
        }
    }

    private void PopulateBlueprints()
    {
        IEnumerable<StructureBlueprint> query = BlueprintCatalog.AllBlueprints;

        if (!string.IsNullOrEmpty(_searchQuery))
        {
            query = query.Where(b =>
                b.DisplayName.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
                b.Description.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
                b.ProvenanceLore.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) ||
                b.Category.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase));
        }

        if (_filterBlueprintCategory != "All")
        {
            query = query.Where(b => b.Category.Equals(_filterBlueprintCategory, StringComparison.OrdinalIgnoreCase));
        }

        var list = query.ToList();
        _countLabel.Text = $"Showing: {list.Count} / {BlueprintCatalog.AllBlueprints.Count} Blueprints";

        foreach (var bp in list)
        {
            _itemListContainer.AddChild(CreateBlueprintCard(bp));
        }
    }

    private PanelContainer CreateItemCard(MicroVoxelItemCatalog.ItemDefinition item)
    {
        var card = new PanelContainer { CustomMinimumSize = new Vector2(320, 42) };
        var cardStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.13f, 0.18f, 0.90f),
            BorderWidthBottom = 1, BorderWidthLeft = 1,
            BorderWidthRight = 1, BorderWidthTop = 1,
            BorderColor = new Color(0.20f, 0.28f, 0.38f, 0.8f),
            CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
            CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4,
            ContentMarginLeft = 6, ContentMarginRight = 6,
            ContentMarginTop = 3, ContentMarginBottom = 3
        };
        card.AddThemeStyleboxOverride("panel", cardStyle);

        var hbox = new HBoxContainer(); hbox.AddThemeConstantOverride("separation", 8);
        card.AddChild(hbox);

        var iconTex = PixelArtToolIconGenerator.GetIcon(item.Key);
        var iconRect = new TextureRect
        {
            Texture = iconTex,
            CustomMinimumSize = new Vector2(32, 32),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest
        };
        hbox.AddChild(iconRect);

        var vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        hbox.AddChild(vbox);

        var nameLabel = new Label { Text = item.DisplayName, ClipText = true };
        nameLabel.AddThemeFontSizeOverride("font_size", 12);
        nameLabel.AddThemeColorOverride("font_color", Colors.White);
        vbox.AddChild(nameLabel);

        var catLabel = new Label { Text = $"{item.Category} • {item.Material} ({item.MassKg:F1}kg)", ClipText = true };
        catLabel.AddThemeFontSizeOverride("font_size", 10);
        catLabel.AddThemeColorOverride("font_color", new Color(0.55f, 0.68f, 0.82f));
        vbox.AddChild(catLabel);

        card.GuiInput += (ev) =>
        {
            if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                SelectItem(item);
                if (mb.DoubleClick)
                {
                    OnPrimaryActionClicked();
                }
            }
        };

        return card;
    }

    private PanelContainer CreateBlueprintCard(StructureBlueprint bp)
    {
        var card = new PanelContainer { CustomMinimumSize = new Vector2(320, 42) };
        var cardStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.14f, 0.22f, 0.90f),
            BorderWidthBottom = 1, BorderWidthLeft = 1,
            BorderWidthRight = 1, BorderWidthTop = 1,
            BorderColor = new Color(0.15f, 0.45f, 0.75f, 0.8f),
            CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
            CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4,
            ContentMarginLeft = 6, ContentMarginRight = 6,
            ContentMarginTop = 3, ContentMarginBottom = 3
        };
        card.AddThemeStyleboxOverride("panel", cardStyle);

        var hbox = new HBoxContainer(); hbox.AddThemeConstantOverride("separation", 8);
        card.AddChild(hbox);

        var bpIcon = new Label { Text = "📐", CustomMinimumSize = new Vector2(30, 30), HorizontalAlignment = HorizontalAlignment.Center };
        bpIcon.AddThemeFontSizeOverride("font_size", 18);
        hbox.AddChild(bpIcon);

        var vbox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        hbox.AddChild(vbox);

        var nameLabel = new Label { Text = bp.DisplayName, ClipText = true };
        nameLabel.AddThemeFontSizeOverride("font_size", 12);
        nameLabel.AddThemeColorOverride("font_color", new Color(0.35f, 0.90f, 1.0f));
        vbox.AddChild(nameLabel);

        var catLabel = new Label { Text = $"{bp.Category} • {bp.SizeX}x{bp.SizeY}x{bp.SizeZ} ({bp.Voxels.Count} Blocks)", ClipText = true };
        catLabel.AddThemeFontSizeOverride("font_size", 10);
        catLabel.AddThemeColorOverride("font_color", new Color(0.60f, 0.80f, 0.95f));
        vbox.AddChild(catLabel);

        card.GuiInput += (ev) =>
        {
            if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                SelectBlueprint(bp);
                if (mb.DoubleClick)
                {
                    OnPrimaryActionClicked();
                }
            }
        };

        return card;
    }

    public void SelectItem(MicroVoxelItemCatalog.ItemDefinition item)
    {
        _selectedItem = item;
        _selectedBlueprint = null;

        var mesh = MicroVoxelItemCatalog.GetMesh(item.Key);
        var mat = MicroVoxelItemCatalog.GetMaterial(item.Key);
        if (_displayMeshInstance != null)
        {
            _displayMeshInstance.Mesh = mesh;
            _displayMeshInstance.MaterialOverride = mat;
            _displayMeshInstance.Position = Vector3.Zero;
            _cameraDist = 0.45f;
        }

        _itemNameLabel.Text = item.DisplayName;
        _categoryLabel.Text = $"Category: {item.Category.ToString().ToUpperInvariant()}";
        _materialLabel.Text = $"DF Material: {item.Material} ({GetMaterialDensity(item.Material):F0} kg/m³)";
        _massLabel.Text = $"Physical Mass: {item.MassKg:F2} kg";
        _sharpnessLabel.Text = $"Sharpness: {(item.Sharpness * 100):F0}% | Area: {item.ContactAreaMm2:F1} mm²";
        _yieldLabel.Text = $"Shear Yield: {item.YieldKpa:F0} kPa";
        string loreStr = string.IsNullOrEmpty(item.EraLore) ? "" : $"\n[color=#81c784]Lore Adaptation:[/color] {item.EraLore}\n";
        _descriptionLabel.Text = $"[color=#ffd54f]Game Provenance:[/color] {item.Provenance}{loreStr}\n{item.Description}";
        _primaryActionButton.Text = $"⚔️ EQUIP {item.DisplayName.ToUpperInvariant()}";
        _primaryActionButton.AddThemeColorOverride("font_color", new Color(0.2f, 0.95f, 0.55f));

        _autoRotate = true;
    }

    public void SelectBlueprint(StructureBlueprint bp)
    {
        _selectedBlueprint = bp;
        _selectedItem = null;

        // Render preview mesh of the blueprint in the 3D SubViewport turntable!
        var mesh = BuildBlueprintPreviewMesh(bp);
        if (_displayMeshInstance != null)
        {
            _displayMeshInstance.Mesh = mesh;
            // Center the structure in turntable view
            _displayMeshInstance.Position = new Vector3(-bp.SizeX * 0.05f * 0.5f, -bp.SizeY * 0.05f * 0.5f, -bp.SizeZ * 0.05f * 0.5f);
            _cameraDist = MathF.Max(bp.SizeX, MathF.Max(bp.SizeY, bp.SizeZ)) * 0.08f + 0.35f;
        }

        _itemNameLabel.Text = bp.DisplayName;
        _categoryLabel.Text = $"Structure Category: {bp.Category.ToUpperInvariant()}";
        _materialLabel.Text = $"Dimensions: {bp.SizeX}w x {bp.SizeY}h x {bp.SizeZ}d";
        _massLabel.Text = $"Discrete Block Count: {bp.Voxels.Count} Voxels";
        _sharpnessLabel.Text = $"Construction Discipline: Dwarven Masonry";
        _yieldLabel.Text = $"Structural Integrity: 100% Solid Bedrock Anchor";
        _descriptionLabel.Text = $"[color=#00e5ff]Commander Blueprint:[/color] {bp.ProvenanceLore}\n\n{bp.Description}";
        _primaryActionButton.Text = $"📐 PROJECT BLUEPRINT ON MAP";
        _primaryActionButton.AddThemeColorOverride("font_color", new Color(0.0f, 0.95f, 1.0f));

        _autoRotate = true;
    }

    private static Mesh BuildBlueprintPreviewMesh(StructureBlueprint bp)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float scale = 0.05f; // Shrunk for turntable pedestal

        for (int i = 0; i < bp.Voxels.Count; i++)
        {
            var bv = bp.Voxels[i];
            if (bv.Material == MaterialId.None) continue;

            Color col = bv.Material switch
            {
                MaterialId.RockGranite => new Color(0.55f, 0.50f, 0.48f),
                MaterialId.RockBasalt => new Color(0.22f, 0.22f, 0.25f),
                MaterialId.RockLimestone => new Color(0.78f, 0.74f, 0.65f),
                MaterialId.MetalIron => new Color(0.65f, 0.68f, 0.72f),
                MaterialId.MetalSteel => new Color(0.80f, 0.85f, 0.90f),
                MaterialId.WoodOak => new Color(0.55f, 0.38f, 0.22f),
                MaterialId.SoilSilt => new Color(0.35f, 0.28f, 0.20f),
                MaterialId.SoilLoam => new Color(0.42f, 0.30f, 0.18f),
                MaterialId.LiquidWater => new Color(0.15f, 0.45f, 0.90f),
                MaterialId.LiquidMagma => new Color(0.95f, 0.35f, 0.05f),
                MaterialId.GemSapphire => new Color(0.20f, 0.65f, 0.95f),
                MaterialId.FloraPlumpHelmet => new Color(0.65f, 0.25f, 0.75f),
                _ => new Color(0.5f, 0.5f, 0.5f)
            };

            float x0 = bv.RelX * scale, x1 = x0 + scale * 0.94f;
            float y0 = bv.RelY * scale, y1 = y0 + scale * 0.94f;
            float z0 = bv.RelZ * scale, z1 = z0 + scale * 0.94f;

            AddPreviewCube(st, x0, x1, y0, y1, z0, z1, col);
        }

        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.65f,
            Metallic = 0.10f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        var mesh = st.Commit();
        if (mesh.GetSurfaceCount() > 0)
        {
            mesh.SurfaceSetMaterial(0, mat);
        }
        return mesh;
    }

    private static void AddPreviewCube(SurfaceTool st, float x0, float x1, float y0, float y1, float z0, float z1, Color col)
    {
        // Top (+Y)
        st.SetColor(col * 1.15f);
        AddQuad(st, new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), new Vector3(x0, y1, z0), Vector3.Up);
        // Bottom (-Y)
        st.SetColor(col * 0.65f);
        AddQuad(st, new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), Vector3.Down);
        // South (+Z)
        st.SetColor(col * 1.00f);
        AddQuad(st, new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), Vector3.Back);
        // North (-Z)
        st.SetColor(col * 0.85f);
        AddQuad(st, new Vector3(x1, y0, z0), new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), Vector3.Forward);
        // East (+X)
        st.SetColor(col * 0.90f);
        AddQuad(st, new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), Vector3.Right);
        // West (-X)
        st.SetColor(col * 0.88f);
        AddQuad(st, new Vector3(x0, y0, z0), new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), Vector3.Left);
    }

    private static void AddQuad(SurfaceTool st, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal)
    {
        // Strict Godot 4 Clockwise (CW) front-facing winding: (p0, p2, p1) and (p0, p3, p2)
        st.SetNormal(normal);
        st.AddVertex(p0); st.AddVertex(p2); st.AddVertex(p1);
        st.SetNormal(normal);
        st.AddVertex(p0); st.AddVertex(p3); st.AddVertex(p2);
    }

    private void OnPrimaryActionClicked()
    {
        if (_currentSection == ActiveSection.Items && _selectedItem != null)
        {
            OnItemEquipped?.Invoke(_selectedItem);
            ShowToast($"⚔️ Equipped {_selectedItem.DisplayName} to Active Hand!");
        }
        else if (_currentSection == ActiveSection.Blueprints && _selectedBlueprint != null)
        {
            OnBlueprintSelected?.Invoke(_selectedBlueprint);
            if (_isStandaloneMode)
            {
                ShowToast($"📐 Blueprint '{_selectedBlueprint.DisplayName}' active in 3D!\n(Launch Master Specimen Hub or World to stamp onto terrain)");
            }
            else
            {
                CloseModal();
            }
        }
    }

    public void ShowToast(string message)
    {
        if (_statusToastLabel != null)
        {
            _statusToastLabel.Text = message;
        }
    }

    public void QuickEquipSlot(int slotIndex)
    {
        if (_currentSection == ActiveSection.Items && _selectedItem != null)
        {
            OnItemEquipped?.Invoke(_selectedItem);
            ShowToast($"⚔️ Equipped {_selectedItem.DisplayName} into Slot {slotIndex + 1}!");
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible) return;

        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.V || keyEvent.Keycode == Key.F5)
            {
                ToggleViewerCameraMode();
                GetViewport().SetInputAsHandled();
                return;
            }

            // Hotbar quick slot keys 1-9
            if (keyEvent.Keycode >= Key.Key1 && keyEvent.Keycode <= Key.Key9)
            {
                int slot = (int)(keyEvent.Keycode - Key.Key1);
                QuickEquipSlot(slot);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public void ToggleViewerCameraMode()
    {
        if (_viewerCameraMode == ViewerCameraMode.PedestalOrbit)
        {
            _viewerCameraMode = ViewerCameraMode.FirstPersonViewmodel;
        }
        else if (_viewerCameraMode == ViewerCameraMode.FirstPersonViewmodel)
        {
            _viewerCameraMode = (_currentSection == ActiveSection.Blueprints)
                ? ViewerCameraMode.ArchitecturalPlan
                : ViewerCameraMode.PedestalOrbit;
        }
        else
        {
            _viewerCameraMode = ViewerCameraMode.PedestalOrbit;
        }

        ApplyViewerCameraMode();
        OnViewSwapRequested?.Invoke();
    }

    private void ApplyViewerCameraMode()
    {
        if (_swapViewBtn != null)
        {
            _swapViewBtn.Text = _viewerCameraMode switch
            {
                ViewerCameraMode.PedestalOrbit => "👁️ VIEW: [PEDESTAL ORBIT] (V / F5)",
                ViewerCameraMode.FirstPersonViewmodel => "👁️ VIEW: [FIRST-PERSON HAND] (V / F5)",
                ViewerCameraMode.ArchitecturalPlan => "👁️ VIEW: [ARCHITECTURAL PLAN] (V / F5)",
                _ => "👁️ SWAP CAMERA (V / F5)"
            };
        }

        if (_pedestalInstance != null)
        {
            _pedestalInstance.Visible = (_viewerCameraMode == ViewerCameraMode.PedestalOrbit);
        }

        if (_firstPersonArmRig != null)
        {
            _firstPersonArmRig.Visible = (_viewerCameraMode == ViewerCameraMode.FirstPersonViewmodel && _currentSection == ActiveSection.Items);
        }

        if (_displayMeshInstance != null)
        {
            if (_viewerCameraMode == ViewerCameraMode.FirstPersonViewmodel && _currentSection == ActiveSection.Items)
            {
                _displayMeshInstance.Position = new Vector3(0.12f, -0.07f, 0.15f);
                _displayMeshInstance.RotationDegrees = new Vector3(-35, 25, -20);
            }
            else
            {
                _displayMeshInstance.Position = Vector3.Zero;
                _displayMeshInstance.RotationDegrees = Vector3.Zero;
            }
        }

        if (_viewerCamera != null)
        {
            if (_viewerCameraMode == ViewerCameraMode.FirstPersonViewmodel)
            {
                _viewerCamera.Position = new Vector3(0, 0, 0.40f);
                _viewerCamera.RotationDegrees = new Vector3(-6, 0, 0);
            }
            else if (_viewerCameraMode == ViewerCameraMode.ArchitecturalPlan)
            {
                _viewerCamera.Position = new Vector3(0, 0.90f, 0.001f);
                _viewerCamera.RotationDegrees = new Vector3(-90, 0, 0);
            }
            else
            {
                _viewerCamera.Position = new Vector3(0, 0.05f, _cameraDist);
                _viewerCamera.RotationDegrees = Vector3.Zero;
            }
        }
    }

    public void OpenModal(bool preferBlueprints = false)
    {
        Visible = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        if (preferBlueprints)
        {
            SwitchSection(ActiveSection.Blueprints);
        }
        else
        {
            SwitchSection(ActiveSection.Items);
        }
        _searchBar.GrabFocus();
    }

    public void CloseModal()
    {
        Visible = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        OnGalleryClosed?.Invoke();
    }

    public void ToggleModal(bool preferBlueprints = false)
    {
        if (Visible) CloseModal();
        else OpenModal(preferBlueprints);
    }

    private void Setup3DViewerScene()
    {
        var root3D = new Node3D { Name = "ViewerRoot" };
        _subViewport.AddChild(root3D);

        _viewerCamera = new Camera3D
        {
            Position = new Vector3(0, 0.05f, _cameraDist),
            Fov = 42f
        };
        root3D.AddChild(_viewerCamera);

        var keyLight = new DirectionalLight3D
        {
            Position = new Vector3(2, 3, 2),
            RotationDegrees = new Vector3(-35, 45, 0),
            LightColor = new Color(1.0f, 0.98f, 0.92f),
            LightEnergy = 1.8f
        };
        root3D.AddChild(keyLight);

        var fillLight = new OmniLight3D
        {
            Position = new Vector3(-2, 1, 2),
            LightColor = new Color(0.55f, 0.75f, 1.0f),
            LightEnergy = 1.2f,
            OmniRange = 8.0f
        };
        root3D.AddChild(fillLight);

        _modelPivot = new Node3D { Name = "ModelPivot" };
        root3D.AddChild(_modelPivot);

        var pedestalMesh = new CylinderMesh
        {
            TopRadius = 0.35f,
            BottomRadius = 0.38f,
            Height = 0.04f
        };
        var pedestalMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.12f, 0.14f, 0.18f),
            Roughness = 0.25f,
            Metallic = 0.45f
        };
        _pedestalInstance = new MeshInstance3D
        {
            Mesh = pedestalMesh,
            MaterialOverride = pedestalMat,
            Position = new Vector3(0, -0.22f, 0)
        };
        root3D.AddChild(_pedestalInstance);

        // Forearm & Hand Rig for First-Person Viewmodel
        _firstPersonArmRig = new Node3D { Name = "FirstPersonArmRig", Visible = false };
        root3D.AddChild(_firstPersonArmRig);

        var sleeveMesh = new BoxMesh { Size = new Vector3(0.065f, 0.065f, 0.22f) };
        var sleeveMat = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.28f, 0.38f), Roughness = 0.85f };
        var sleeveInst = new MeshInstance3D { Mesh = sleeveMesh, MaterialOverride = sleeveMat, Position = new Vector3(0.18f, -0.16f, 0.28f), RotationDegrees = new Vector3(-20, 15, -10) };
        _firstPersonArmRig.AddChild(sleeveInst);

        var handMesh = new BoxMesh { Size = new Vector3(0.055f, 0.055f, 0.07f) };
        var handMat = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.68f, 0.54f), Roughness = 0.90f };
        var handInst = new MeshInstance3D { Mesh = handMesh, MaterialOverride = handMat, Position = new Vector3(0.14f, -0.10f, 0.18f), RotationDegrees = new Vector3(-25, 20, -15) };
        _firstPersonArmRig.AddChild(handInst);

        _displayMeshInstance = new MeshInstance3D
        {
            Name = "DisplayItem",
            Position = Vector3.Zero
        };
        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.55f,
            Metallic = 0.15f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        _displayMeshInstance.MaterialOverride = mat;
        _modelPivot.AddChild(_displayMeshInstance);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;

        if (_viewerCameraMode == ViewerCameraMode.PedestalOrbit)
        {
            if (_autoRotate && !_isDragging)
            {
                _modelYaw += (float)delta * 0.8f;
            }

            if (_modelPivot != null)
            {
                _modelPivot.Rotation = new Vector3(_modelPitch, _modelYaw, 0);
            }

            if (_viewerCamera != null)
            {
                _viewerCamera.Position = new Vector3(0, 0.05f, _cameraDist);
                _viewerCamera.RotationDegrees = Vector3.Zero;
            }
        }
        else if (_viewerCameraMode == ViewerCameraMode.FirstPersonViewmodel)
        {
            float time = (float)Time.GetTicksMsec() * 0.002f;
            float swayX = Mathf.Sin(time) * 0.004f;
            float swayY = Mathf.Cos(time * 2f) * 0.003f;
            if (_firstPersonArmRig != null)
            {
                _firstPersonArmRig.Position = new Vector3(swayX, swayY, 0);
            }
            if (_displayMeshInstance != null)
            {
                _displayMeshInstance.Position = new Vector3(0.12f + swayX, -0.07f + swayY, 0.15f);
            }
        }
    }

    private void OnViewportGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                _isDragging = mb.Pressed;
                _lastMousePos = mb.Position;
                if (mb.Pressed) _autoRotate = false;
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                _cameraDist = Mathf.Clamp(_cameraDist - 0.06f, 0.20f, 2.50f);
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                _cameraDist = Mathf.Clamp(_cameraDist + 0.06f, 0.20f, 2.50f);
            }
        }
        else if (@event is InputEventMouseMotion mm && _isDragging)
        {
            Vector2 delta = mm.Position - _lastMousePos;
            _lastMousePos = mm.Position;

            _modelYaw += delta.X * 0.012f;
            _modelPitch = Mathf.Clamp(_modelPitch + delta.Y * 0.012f, -Mathf.Pi * 0.45f, Mathf.Pi * 0.45f);
        }
    }

    private static float GetMaterialDensity(MaterialId mat)
    {
        return mat switch
        {
            MaterialId.MetalIron => 7850f,
            MaterialId.MetalSteel => 7900f,
            MaterialId.MetalBronze => 8800f,
            MaterialId.MetalBrass => 8500f,
            MaterialId.MetalAdamantine => 200f,
            MaterialId.RockGranite => 2700f,
            MaterialId.RockBasalt => 3000f,
            MaterialId.RockLimestone => 2600f,
            MaterialId.WoodOak => 680f,
            MaterialId.WoodTowerCap => 620f,
            MaterialId.FloraPlumpHelmet => 920f,
            MaterialId.Bone => 1900f,
            MaterialId.LiquidWater => 1000f,
            MaterialId.LiquidMagma => 2600f,
            _ => 1500f
        };
    }
}
