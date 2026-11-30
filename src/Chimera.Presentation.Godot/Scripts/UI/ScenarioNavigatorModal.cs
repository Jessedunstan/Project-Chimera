using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Unmanaged descriptor for a playable 3D Proving Ground scenario.
/// </summary>
public record ScenarioEntry(
    string Id,
    string Title,
    string Icon,
    Vector3 Position,
    string Subtitle,
    string Description,
    string Category
);

/// <summary>
/// High-contrast, visual Proving Ground Scenario Navigator Modal [F4].
/// Provides 1-click visual teleportation, keyword filtering, and in-world landmark inspection
/// eliminating the need for players to memorize or manually type console commands.
/// Strictly adheres to Law VIII (Anti-Fake-Control Mandate) and Law I (Model-View Separation).
/// </summary>
public partial class ScenarioNavigatorModal : Control
{
    private PanelContainer _modalPanel = null!;
    private LineEdit _searchEdit = null!;
    private VBoxContainer _cardList = null!;
    private ScrollContainer _scrollContainer = null!;
    private bool _isOpen = false;

    public bool IsOpen => _isOpen;

    public event Action<Vector3, string>? OnScenarioTeleportRequested;
    public event Action<bool>? OnModalToggled;

    public static readonly List<ScenarioEntry> Scenarios = new()
    {
        new(
            "magma",
            "Cavern 3 Magma Caldera & Quenching",
            "🌋",
            new Vector3(470, -48, -345),
            "1200°C Basalt Caldera & Steam Vitrification",
            "Deep subterranean lava reservoir. Experience boiling contact with water, 1:1600 steam expansion plumes, and rapid amorphous obsidian vitrification.",
            "Caverns & Hazards"
        ),
        new(
            "debris",
            "Canyon Talus Slope & Granular Avalanche",
            "🏔️",
            new Vector3(482, 60, -330),
            "Mohr-Coulomb 38° Angle-of-Repose Scree Slopes",
            "Steep canyon fault wall with continuous granular mass-conserved cellular slumps (ΔV = 0), boulder talus aprons, and acoustic rockfall telemetry.",
            "Geology & Mining"
        ),
        new(
            "dam",
            "Fluvial Sluice Gate & Hydrostatic Dam",
            "🌊",
            new Vector3(466, 59, -356),
            "High-Pressure Sluice & Inverted Siphon Air-Trap",
            "Dual-material stone dam across the gorge outflow. Test orifice discharge formulas, inverted siphon flood seals, and physical dam mining breaches.",
            "Hydrology & Fluids"
        ),
        new(
            "brewery",
            "Starter Outpost & Runic Alembic Brewery",
            "🍺",
            new Vector3(478, 60, -344),
            "Colony Granite Shelter & Plump Helmet Distillation",
            "Starter residential bunker featuring fermentation stills, copper alembic retort, barrel aging cellar, and living quarters.",
            "Colony & Crafting"
        ),
        new(
            "forge",
            "Dwarven Forge & Runic Kinetic Anvil",
            "⚒️",
            new Vector3(475, 60, -340),
            "Universal Kinetic Striker & Metalworking Station",
            "In-world blacksmithing hub with runic power engraving anvil, mechanical grindstone tool sharpening, and bronze ingot casting beds.",
            "Colony & Crafting"
        ),
        new(
            "crossbow",
            "Hunting Crossbow & Ballistic Firing Range",
            "🏹",
            new Vector3(468, 60, -335),
            "20-Bolt Ballistic Crossbow with Gravity Flight Drop",
            "Practice range equipped with target dummies. Test 60Hz discrete projectile trajectories, tip contact sharpness, and kinematic impact recoil.",
            "Combat & Defense"
        ),
        new(
            "shaft",
            "Multi-Level Cavern Vertical Shaft Portal",
            "🕳️",
            new Vector3(470, 40, -345),
            "Take-Two Water Brake Deceleration Portal",
            "Deep vertical mine shaft descending directly from the surface outpost to Cavern Layer 1, featuring deep water brake impact arrestors.",
            "Caverns & Hazards"
        ),
        new(
            "spore",
            "Fungal Spore Bioluminescence Grotto",
            "🍄",
            new Vector3(471, 22, -346),
            "Cavern Layer 1 Flora & Troglodyte Ecosystem",
            "Subterranean cavern with glowing fungal spore particles, plump helmet mushroom beds, cave wheat crops, and troglodyte burrows.",
            "Ecology & Flora"
        ),
        new(
            "sunken_sea",
            "Cavern Layer 2 Sunken Sea Hydraulic Flow",
            "⛵",
            new Vector3(470, -18, -345),
            "Subterranean Lake & Giant Olm Aquatic Predator",
            "Enormous subterranean reservoir with aquatic predator AI, underwater current vectors, and drowned stalactite grottos.",
            "Caverns & Hazards"
        ),
        new(
            "trade_depot",
            "Surface Colony Dwarven Trade Depot",
            "⚖️",
            new Vector3(485, 61, -340),
            "Caravan Trading Post & Commodity Valuation",
            "Surface trading outpost supporting incoming dwarven merchant caravans, commodity exchange, and physical crate storage logistics.",
            "Colony & Crafting"
        ),
        new(
            "magic",
            "Continuous Spellcrafting & Arcane Hotbar [Q]",
            "✨",
            new Vector3(472, 60, -342),
            "Unmanaged Physics Tensors & Runic Hand Rig",
            "Continuous slider spellcrafting engine. Press [Q] to toggle Arcane Hotbar with runic viewmodel hand rig; press [M] or type /magic to open the Spellcrafting Matrix.",
            "Magic & Arcana"
        ),
        new(
            "smooth",
            "Dual Contouring Smooth Terrain & Cleavage",
            "🌐",
            new Vector3(470, 60, -345),
            "QEF Sharp Corners, Smooth Soils & /mesher smooth",
            "Organic isosurface extraction preserving crisp rock cleavage and botanical silhouettes. Switch between smooth and blocky terrain with /mesher smooth and /mesher blocky.",
            "World & Meshing"
        ),
        new(
            "river",
            "Macro-Geometry River Gorges & Fluvial Incision",
            "🏞️",
            new Vector3(438, 60, -377),
            "Continental Fluvial Drainage & Parabolic Canyons",
            "Procedural river networks incising smooth parabolic canyon valleys across continuous lithology talus and pressurized 0-7 fluid hydrology.",
            "Hydrology & Fluids"
        ),
        new(
            "flora",
            "Cavern Flora & Fungal Agriculture",
            "🌾",
            new Vector3(468, 60, -342),
            "Plump Helmet Crops & Golden Cave Wheat Harvesting",
            "Subterranean agriculture beds with 60Hz fungal growth loops. Right-click silt to plant seeds, Left-click mature crops to harvest sheaves into backpack.",
            "Ecology & Flora"
        ),
        new(
            "crack",
            "Structural Crack Lattice & Griffith Energy Release",
            "⚡",
            new Vector3(467, 61, -348),
            "Griffith Fracture Mechanics & Acoustic Micro-Seismic Emissions",
            "Discrete 60Hz crack lattice propagation. Mining stone triggers tensile stress redistribution, sub-critical micro-fracture creep, Rayleigh crack extension, and acoustic emission creaks.",
            "Physics & Mechanics"
        ),
        new(
            "minecart",
            "High-Speed Minecart Rail Network & Centrifugal Flanges",
            "🚂",
            new Vector3(465, 60, -341),
            "Gravity Slopes, Powered Boosters & Derailment Dynamics",
            "Discrete 60Hz rail physics with 45° slope acceleration, powered booster rollers, heavy cargo mass inertia, elastic bumper buffer rebounds, and centrifugal curve derailment at >16.5 m/s.",
            "Physics & Mechanics"
        ),
        new(
            "interior",
            "Procedural Interiors & Cantilever Mining Safety",
            "🏛️",
            new Vector3(473, 61, -342),
            "Cantilever Span Safety, Acoustic Groans & Grammars",
            "Discrete 60Hz cantilever safety evaluation calculating max permissible spans before cave-in, emitting 40-120Hz acoustic groans, constraint room partition grammars, and mass-conserving granular soil displacement.",
            "Engineering & Architecture"
        ),
        new(
            "kinematics",
            "Procedural Vertebral Kinematics & Analytical Leg IK",
            "🦴",
            new Vector3(472, 61, -343),
            "Multi-Vertebra Spine Dynamics & Postural Balance",
            "Discrete 60Hz vertebral spine chain with angular PD spring-dampers, center-of-mass balance recovery, and analytical two-bone cosine IK for uneven terrain locomotion.",
            "Physics & Mechanics"
        ),
        new(
            "shaft",
            "Multi-Level Vertical Shaft Navigation & Portal Routing",
            "🌀",
            new Vector3(472, 61, -348),
            "Multi-Level Apertures, Gravity Chutes & Hoist Physics",
            "Discrete 60Hz multi-level vertical routing connecting surface colonies to deep caverns across ladders, helical spiral stairs, gravity chutes with hydrodynamic cushions, and mechanical hoists with 0 heap allocation.",
            "Engineering & Architecture"
        ),
        new(
            "thermo",
            "Thermal Thermodynamics & Fourier Conduction",
            "🔥",
            new Vector3(474, 61, -344),
            "Fourier 3D Conduction, Phase Changes & Obsidian Quenching",
            "Discrete 60Hz 3D Fourier heat conduction, enthalpy-driven phase transitions, magma-water contact obsidian vitrification, and cryogenic ice-wedge tensile rock fractures.",
            "Physics & Mechanics"
        ),
        new(
            "uniphysics",
            "Universal Lattice Physics & Phase Transport",
            "⚛️",
            new Vector3(472, 60, -344),
            "Conservative Mass/Momentum Flux & Yield Criterion",
            "Discrete 60Hz universal cell lattice physics. Governs solid, liquid, gas, and plasma phase transport, hydrostatic pressure, Navier-Stokes momentum flux, and yield fracture tensor mechanics with 0 heap allocation.",
            "Physics & Mechanics"
        ),
        new(
            "spawn",
            "Surface Colony Spawn Point",
            "🏰",
            new Vector3(470, 60, -345),
            "Surface Glacial Canyon Overlook & Continental Outcrop",
            "Safe starting elevation with 2-block headroom clearance, overlooking the glacial canyon and mountain pass.",
            "Exploration"
        )
    };

    public void ConfigureDynamicSpawns(Func<string, Vector3?> spawnResolver)
    {
        for (int i = 0; i < Scenarios.Count; i++)
        {
            var s = Scenarios[i];
            var resolved = spawnResolver(s.Id);
            if (resolved.HasValue)
            {
                Scenarios[i] = s with { Position = resolved.Value };
            }
        }
        if (_cardList != null)
        {
            PopulateScenarioCards("");
        }
    }

    public override void _Ready()
    {
        Name = "ScenarioNavigatorModal";
        AnchorLeft = 0.0f;
        AnchorRight = 1.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 1.0f;
        Visible = false;

        // Semi-transparent dark background dim
        var backdrop = new ColorRect
        {
            AnchorLeft = 0.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 1.0f,
            Color = new Color(0.02f, 0.04f, 0.08f, 0.78f)
        };
        AddChild(backdrop);

        // Centered Window Panel
        _modalPanel = new PanelContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -380,
            OffsetRight = 380,
            OffsetTop = -280,
            OffsetBottom = 280,
            CustomMinimumSize = new Vector2(760, 560)
        };
        var modalStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.09f, 0.15f, 0.98f),
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderColor = new Color(0.18f, 0.70f, 0.95f, 0.90f),
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 14,
            ContentMarginBottom = 14
        };
        _modalPanel.AddThemeStyleboxOverride("panel", modalStyle);
        AddChild(_modalPanel);

        var mainVBox = new VBoxContainer();
        _modalPanel.AddChild(mainVBox);

        // Header
        var titleRow = new HBoxContainer();
        mainVBox.AddChild(titleRow);

        var headerTitle = new Label
        {
            Text = "🧭  PROVING GROUND SCENARIO NAVIGATOR",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        headerTitle.AddThemeFontSizeOverride("font_size", 18);
        headerTitle.AddThemeColorOverride("font_color", new Color(0.20f, 0.85f, 1.0f));
        titleRow.AddChild(headerTitle);

        var closeButton = new Button
        {
            Text = " ✕ Close [F4/ESC] "
        };
        closeButton.AddThemeFontSizeOverride("font_size", 13);
        closeButton.Pressed += Close;
        titleRow.AddChild(closeButton);

        var subHeader = new Label
        {
            Text = "Click any scenario card below to warp your avatar and camera directly to the proving ground.",
            Modulate = new Color(0.70f, 0.78f, 0.88f)
        };
        subHeader.AddThemeFontSizeOverride("font_size", 12);
        mainVBox.AddChild(subHeader);

        // Spacing
        mainVBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        // Search Edit Box
        _searchEdit = new LineEdit
        {
            PlaceholderText = "🔍 Filter scenarios (e.g., magma, talus, dam, brewery, forge, cavern)...",
            CustomMinimumSize = new Vector2(0, 36)
        };
        _searchEdit.AddThemeFontSizeOverride("font_size", 13);
        _searchEdit.TextChanged += OnSearchTextChanged;
        mainVBox.AddChild(_searchEdit);

        // Spacing
        mainVBox.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        // Scroll Container with Cards
        _scrollContainer = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever
        };
        mainVBox.AddChild(_scrollContainer);

        _cardList = new VBoxContainer();
        _scrollContainer.AddChild(_cardList);

        if (_cardList != null)
        {
            PopulateScenarioCards("");
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.F4)
            {
                Toggle();
                GetViewport().SetInputAsHandled();
            }
            else if (_isOpen && keyEvent.Keycode == Key.Escape)
            {
                Close();
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public void Toggle()
    {
        if (_isOpen) Close();
        else Open();
    }

    public void Open()
    {
        _isOpen = true;
        Visible = true;
        _searchEdit.Text = "";
        PopulateScenarioCards("");
        _searchEdit.GrabFocus();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        OnModalToggled?.Invoke(true);
    }

    public void Close()
    {
        _isOpen = false;
        Visible = false;
        _searchEdit.ReleaseFocus();
        Input.MouseMode = Input.MouseModeEnum.Captured;
        OnModalToggled?.Invoke(false);
    }

    private void OnSearchTextChanged(string query)
    {
        PopulateScenarioCards(query);
    }

    private void PopulateScenarioCards(string filter)
    {
        if (_cardList == null) return;
        foreach (Node child in _cardList.GetChildren())
        {
            child.QueueFree();
        }

        string cleanFilter = filter.Trim().ToLowerInvariant();

        var matching = Scenarios.Where(s =>
            string.IsNullOrEmpty(cleanFilter) ||
            s.Id.ToLowerInvariant().Contains(cleanFilter) ||
            s.Title.ToLowerInvariant().Contains(cleanFilter) ||
            s.Subtitle.ToLowerInvariant().Contains(cleanFilter) ||
            s.Description.ToLowerInvariant().Contains(cleanFilter) ||
            s.Category.ToLowerInvariant().Contains(cleanFilter)
        ).ToList();

        if (matching.Count == 0)
        {
            var emptyLabel = new Label
            {
                Text = "No scenarios matched your query. Try 'magma', 'debris', 'dam', or 'brewery'.",
                Modulate = new Color(0.6f, 0.6f, 0.7f)
            };
            emptyLabel.AddThemeFontSizeOverride("font_size", 13);
            _cardList.AddChild(emptyLabel);
            return;
        }

        foreach (var scenario in matching)
        {
            var card = CreateScenarioCard(scenario);
            _cardList.AddChild(card);
            _cardList.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        }
    }

    private PanelContainer CreateScenarioCard(ScenarioEntry scenario)
    {
        var panel = new PanelContainer();
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.14f, 0.22f, 0.90f),
            BorderWidthBottom = 1,
            BorderWidthLeft = 3,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderColor = new Color(0.25f, 0.60f, 0.95f, 0.60f),
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 10,
            ContentMarginBottom = 10
        };
        panel.AddThemeStyleboxOverride("panel", style);

        var row = new HBoxContainer();
        panel.AddChild(row);

        // Icon Box
        var iconLabel = new Label
        {
            Text = scenario.Icon,
            CustomMinimumSize = new Vector2(40, 0),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        iconLabel.AddThemeFontSizeOverride("font_size", 24);
        row.AddChild(iconLabel);

        // Info VBox
        var infoVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(infoVBox);

        var topRow = new HBoxContainer();
        infoVBox.AddChild(topRow);

        var titleLabel = new Label
        {
            Text = scenario.Title,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 14);
        titleLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.90f, 0.35f));
        topRow.AddChild(titleLabel);

        var coordsLabel = new Label
        {
            Text = $"XYZ: ({scenario.Position.X:F0}, {scenario.Position.Y:F0}, {scenario.Position.Z:F0})",
            Modulate = new Color(0.40f, 0.85f, 1.0f)
        };
        coordsLabel.AddThemeFontSizeOverride("font_size", 11);
        topRow.AddChild(coordsLabel);

        var subtitleLabel = new Label
        {
            Text = scenario.Subtitle,
            Modulate = new Color(0.85f, 0.88f, 0.92f)
        };
        subtitleLabel.AddThemeFontSizeOverride("font_size", 12);
        infoVBox.AddChild(subtitleLabel);

        var descLabel = new Label
        {
            Text = scenario.Description,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.65f, 0.72f, 0.80f)
        };
        descLabel.AddThemeFontSizeOverride("font_size", 11);
        infoVBox.AddChild(descLabel);

        // Warp Button
        var warpButton = new Button
        {
            Text = $" Warp To {scenario.Icon} ",
            CustomMinimumSize = new Vector2(130, 44),
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        warpButton.AddThemeFontSizeOverride("font_size", 13);
        warpButton.Pressed += () =>
        {
            OnScenarioTeleportRequested?.Invoke(scenario.Position, scenario.Title);
            Close();
        };
        row.AddChild(warpButton);

        return panel;
    }
}
