using System;
using Godot;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// Main Menu controller.
/// Provides world seed creation, alphanumeric seed hashing, world generation parameter sliders,
/// Game Mode (Survival vs Creative), starting camera perspective,
/// and launches the 3D voxel simulation with the configured <see cref="WorldConfig"/>.
/// </summary>
public partial class MainMenu : Control
{
    private LineEdit _seedInput = null!;
    private Button _randomSeedButton = null!;
    private HSlider _renderDistSlider = null!;
    private Label _renderDistLabel = null!;
    private HSlider _cavernDensitySlider = null!;
    private Label _cavernDensityLabel = null!;
    private HSlider _waterLevelSlider = null!;
    private Label _waterLevelLabel = null!;
    private Button _gameModeButton = null!;
    private Button _cameraModeButton = null!;
    private Button _launchButton = null!;
    private Button _designLabButton = null!;
    private Button _quitButton = null!;
    private Label _seedTelemetryLabel = null!;

    private bool _isCreativeMode = false;
    private CameraMode _startingCameraMode = CameraMode.HeroFirstPerson;

    public override void _Ready()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        BuildUiProgrammatically();
    }

    private void BuildUiProgrammatically()
    {
        // Full screen root container
        AnchorRight = 1.0f;
        AnchorBottom = 1.0f;

        // Dark background panel
        var bg = new ColorRect
        {
            Color = new Color(0.06f, 0.08f, 0.12f, 1.0f),
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        AddChild(bg);

        // Center Box
        var center = new CenterContainer
        {
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        AddChild(center);

        var card = new PanelContainer();
        var cardStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.13f, 0.18f, 0.95f),
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            ContentMarginLeft = 32,
            ContentMarginRight = 32,
            ContentMarginTop = 28,
            ContentMarginBottom = 28,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderColor = new Color(0.25f, 0.45f, 0.75f, 0.8f)
        };
        card.AddThemeStyleboxOverride("panel", cardStyle);
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 14);
        card.AddChild(vbox);

        // Title
        var title = new Label
        {
            Text = "PROJECT CHIMERA",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 28);
        title.AddThemeColorOverride("font_color", new Color(0.92f, 0.95f, 1.0f));
        vbox.AddChild(title);

        var subtitle = new Label
        {
            Text = "Infinite 3D Voxel Engine & Multi-Domain Ecosystem Simulation",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        subtitle.AddThemeFontSizeOverride("font_size", 13);
        subtitle.AddThemeColorOverride("font_color", new Color(0.55f, 0.65f, 0.80f));
        vbox.AddChild(subtitle);

        var separator1 = new HSeparator();
        vbox.AddChild(separator1);

        // --- Seed Input Row ---
        var seedHeader = new Label { Text = "World Seed (Text, Numbers or Name):" };
        seedHeader.AddThemeFontSizeOverride("font_size", 14);
        vbox.AddChild(seedHeader);

        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 8);
        vbox.AddChild(seedRow);

        _seedInput = new LineEdit
        {
            Text = "Chimera-Genesis",
            CustomMinimumSize = new Vector2(240, 36)
        };
        _seedInput.TextChanged += OnSeedChanged;
        _seedInput.TextSubmitted += (_) => OnLaunchPressed();
        seedRow.AddChild(_seedInput);

        _randomSeedButton = new Button
        {
            Text = "🎲 Randomize",
            CustomMinimumSize = new Vector2(110, 36)
        };
        _randomSeedButton.Pressed += OnRandomSeedPressed;
        seedRow.AddChild(_randomSeedButton);

        _seedTelemetryLabel = new Label();
        _seedTelemetryLabel.AddThemeFontSizeOverride("font_size", 11);
        _seedTelemetryLabel.AddThemeColorOverride("font_color", new Color(0.4f, 0.8f, 0.5f));
        vbox.AddChild(_seedTelemetryLabel);

        // --- Render Distance Slider ---
        _renderDistLabel = new Label();
        _renderDistLabel.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(_renderDistLabel);

        _renderDistSlider = new HSlider
        {
            MinValue = 4,
            MaxValue = 12,
            Step = 1,
            Value = 8,
            CustomMinimumSize = new Vector2(350, 24)
        };
        _renderDistSlider.ValueChanged += (val) => UpdateRenderDistLabel((int)val);
        vbox.AddChild(_renderDistSlider);

        // --- Cavern Density Slider ---
        _cavernDensityLabel = new Label();
        _cavernDensityLabel.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(_cavernDensityLabel);

        _cavernDensitySlider = new HSlider
        {
            MinValue = 0.5,
            MaxValue = 2.0,
            Step = 0.1,
            Value = 1.0,
            CustomMinimumSize = new Vector2(350, 24)
        };
        _cavernDensitySlider.ValueChanged += (val) => UpdateCavernDensityLabel((float)val);
        vbox.AddChild(_cavernDensitySlider);

        // --- Water Level Slider ---
        _waterLevelLabel = new Label();
        _waterLevelLabel.AddThemeFontSizeOverride("font_size", 13);
        vbox.AddChild(_waterLevelLabel);

        _waterLevelSlider = new HSlider
        {
            MinValue = 30,
            MaxValue = 70,
            Step = 1,
            Value = 56,
            CustomMinimumSize = new Vector2(350, 24)
        };
        _waterLevelSlider.ValueChanged += (val) => UpdateWaterLevelLabel((int)val);
        vbox.AddChild(_waterLevelSlider);

        var separator2 = new HSeparator();
        vbox.AddChild(separator2);

        // --- Game Mode & Starting Perspective Toggles ---
        _gameModeButton = new Button
        {
            Text = "🎮 Mode: Survival (60Hz Physics & DF/RimWorld Mechanics)",
            CustomMinimumSize = new Vector2(350, 36)
        };
        _gameModeButton.Pressed += () =>
        {
            _isCreativeMode = !_isCreativeMode;
            _gameModeButton.Text = _isCreativeMode
                ? "✨ Mode: Creative (Instant Mining & Unlimited Inventory)"
                : "🎮 Mode: Survival (60Hz Physics & DF/RimWorld Mechanics)";
        };
        vbox.AddChild(_gameModeButton);

        _cameraModeButton = new Button
        {
            Text = "🚶 Starting View: Hero First-Person (Minecraft Walk)",
            CustomMinimumSize = new Vector2(350, 36)
        };
        _cameraModeButton.Pressed += () =>
        {
            // Strictly binary toggle: Hero First-Person vs Commander Orbit
            _startingCameraMode = _startingCameraMode == CameraMode.HeroFirstPerson
                ? CameraMode.CommanderOrbit
                : CameraMode.HeroFirstPerson;

            _cameraModeButton.Text = _startingCameraMode == CameraMode.HeroFirstPerson
                ? "🚶 Starting View: Hero First-Person (Minecraft Walk)"
                : "🔭 Starting View: Commander Orbit (DF/RimWorld RTS)";
        };
        vbox.AddChild(_cameraModeButton);

        var separator3 = new HSeparator();
        vbox.AddChild(separator3);

        // --- Action Buttons ---
        _launchButton = new Button
        {
            Text = "🚀 LAUNCH WORLD",
            CustomMinimumSize = new Vector2(350, 44)
        };
        _launchButton.AddThemeFontSizeOverride("font_size", 16);
        _launchButton.Pressed += OnLaunchPressed;
        vbox.AddChild(_launchButton);

        var cartographerButton = new Button
        {
            Text = "🧭 SEED CARTOGRAPHER: Geological Formation Finder",
            CustomMinimumSize = new Vector2(350, 36)
        };
        cartographerButton.AddThemeColorOverride("font_color", new Color(0.22f, 0.74f, 0.97f));
        cartographerButton.AddThemeFontSizeOverride("font_size", 13);
        cartographerButton.Pressed += () =>
        {
            string dashboardHtml = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "dashboard", "cartographer.html"));
            if (!System.IO.File.Exists(dashboardHtml))
            {
                dashboardHtml = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "docs", "dashboard", "cartographer.html"));
            }
            try
            {
                OS.ShellOpen(dashboardHtml);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"Failed to launch cartographer GUI: {ex.Message}");
            }
        };
        vbox.AddChild(cartographerButton);

        var specimenHubButton = new Button
        {
            Text = "🏛️ MASTER SPECIMEN HUB: Living Glass Terrariums",
            CustomMinimumSize = new Vector2(350, 38)
        };
        specimenHubButton.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.25f));
        specimenHubButton.AddThemeFontSizeOverride("font_size", 13);
        specimenHubButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "specimen_hub");
        vbox.AddChild(specimenHubButton);

        _designLabButton = new Button
        {
            Text = "🔬 DESIGN LAB 01: Dual Dam Blowout (Grand Lake Spillway)",
            CustomMinimumSize = new Vector2(350, 36)
        };
        _designLabButton.AddThemeColorOverride("font_color", new Color(0.9f, 0.4f, 1.0f));
        _designLabButton.AddThemeFontSizeOverride("font_size", 13);
        _designLabButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "01_hydrology");
        vbox.AddChild(_designLabButton);

        var debrisProvingGroundButton = new Button
        {
            Text = "🔬 DESIGN LAB 02: Loose Debris & 70m Cliff Cave-In",
            CustomMinimumSize = new Vector2(350, 36)
        };
        debrisProvingGroundButton.AddThemeColorOverride("font_color", new Color(0.2f, 0.95f, 1.0f));
        debrisProvingGroundButton.AddThemeFontSizeOverride("font_size", 13);
        debrisProvingGroundButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "02_debris");
        vbox.AddChild(debrisProvingGroundButton);

        var hazardProvingGroundButton = new Button
        {
            Text = "🔬 DESIGN LAB 03: Natural Hazards & Lake 3 Evacuation",
            CustomMinimumSize = new Vector2(350, 36)
        };
        hazardProvingGroundButton.AddThemeColorOverride("font_color", new Color(0.35f, 0.95f, 0.55f));
        hazardProvingGroundButton.AddThemeFontSizeOverride("font_size", 13);
        hazardProvingGroundButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "03_hazards");
        vbox.AddChild(hazardProvingGroundButton);

        var floraButton = new Button
        {
            Text = "🔬 DESIGN LAB 04: Cavern Flora & Spore Farming",
            CustomMinimumSize = new Vector2(350, 36)
        };
        floraButton.AddThemeColorOverride("font_color", new Color(0.85f, 0.35f, 1.0f));
        floraButton.AddThemeFontSizeOverride("font_size", 13);
        floraButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "04_flora");
        vbox.AddChild(floraButton);

        var magmaButton = new Button
        {
            Text = "🔬 DESIGN LAB 05: Caldera Magma & Steam Expansion",
            CustomMinimumSize = new Vector2(350, 36)
        };
        magmaButton.AddThemeColorOverride("font_color", new Color(1.0f, 0.35f, 0.2f));
        magmaButton.AddThemeFontSizeOverride("font_size", 13);
        magmaButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "05_magma");
        vbox.AddChild(magmaButton);

        var fractureButton = new Button
        {
            Text = "🔬 DESIGN LAB 06: Voxel Fracture & Gorge Stratigraphy",
            CustomMinimumSize = new Vector2(350, 36)
        };
        fractureButton.AddThemeColorOverride("font_color", new Color(1.0f, 0.7f, 0.2f));
        fractureButton.AddThemeFontSizeOverride("font_size", 13);
        fractureButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "06_fracture");
        vbox.AddChild(fractureButton);

        var fowButton = new Button
        {
            Text = "🔬 DESIGN LAB 07: 3D Mountain Massif Fog of War",
            CustomMinimumSize = new Vector2(350, 36)
        };
        fowButton.AddThemeColorOverride("font_color", new Color(0.0f, 0.9f, 1.0f));
        fowButton.AddThemeFontSizeOverride("font_size", 13);
        fowButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "07_fog_of_war");
        vbox.AddChild(fowButton);

        var psychologyButton = new Button
        {
            Text = "🔬 DESIGN LAB 08: Cavern Vault vs Crawlway Psychology",
            CustomMinimumSize = new Vector2(350, 36)
        };
        psychologyButton.AddThemeColorOverride("font_color", new Color(0.4f, 0.8f, 1.0f));
        psychologyButton.AddThemeFontSizeOverride("font_size", 13);
        psychologyButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "08_psychology");
        vbox.AddChild(psychologyButton);

        var troglodyteButton = new Button
        {
            Text = "🔬 DESIGN LAB 09: Troglodytes Lake Swimming & Climbing",
            CustomMinimumSize = new Vector2(350, 36)
        };
        troglodyteButton.AddThemeColorOverride("font_color", new Color(0.2f, 0.9f, 0.5f));
        troglodyteButton.AddThemeFontSizeOverride("font_size", 13);
        troglodyteButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "09_troglodytes");
        vbox.AddChild(troglodyteButton);

        var chimneyButton = new Button
        {
            Text = "🔬 DESIGN LAB 10: 54m Thermal Stack Airway Chimney",
            CustomMinimumSize = new Vector2(350, 36)
        };
        chimneyButton.AddThemeColorOverride("font_color", new Color(1.0f, 0.5f, 0.3f));
        chimneyButton.AddThemeFontSizeOverride("font_size", 13);
        chimneyButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "10_chimney");
        vbox.AddChild(chimneyButton);

        var slidersButton = new Button
        {
            Text = "🔬 DESIGN LAB 11: Continuous Voxel Sliders & Moisture",
            CustomMinimumSize = new Vector2(350, 36)
        };
        slidersButton.AddThemeColorOverride("font_color", new Color(0.6f, 0.9f, 0.3f));
        slidersButton.AddThemeFontSizeOverride("font_size", 13);
        slidersButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "11_sliders");
        vbox.AddChild(slidersButton);

        var geyserButton = new Button
        {
            Text = "🔬 DESIGN LAB 12: High-Pressure Geothermal Geyser",
            CustomMinimumSize = new Vector2(350, 36)
        };
        geyserButton.AddThemeColorOverride("font_color", new Color(0.3f, 0.7f, 1.0f));
        geyserButton.AddThemeFontSizeOverride("font_size", 13);
        geyserButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "12_geyser");
        vbox.AddChild(geyserButton);

        var splatsButton = new Button
        {
            Text = "🔬 DESIGN LAB 14: Master 50-Item Arsenal & Splats",
            CustomMinimumSize = new Vector2(350, 36)
        };
        splatsButton.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.2f));
        splatsButton.AddThemeFontSizeOverride("font_size", 13);
        splatsButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "14_splats");
        vbox.AddChild(splatsButton);

        var macroGeometryButton = new Button
        {
            Text = "🔬 DESIGN LAB 15: Continental Macro-Geometry & Incision",
            CustomMinimumSize = new Vector2(350, 36)
        };
        macroGeometryButton.AddThemeColorOverride("font_color", new Color(0.2f, 1.0f, 0.8f));
        macroGeometryButton.AddThemeFontSizeOverride("font_size", 13);
        macroGeometryButton.Pressed += () => GameManager.LaunchScenario(GetTree(), "15_macro_geometry");
        vbox.AddChild(macroGeometryButton);

        _quitButton = new Button
        {
            Text = "Exit to Desktop",
            CustomMinimumSize = new Vector2(350, 32)
        };
        _quitButton.Pressed += () => GetTree().Quit();
        vbox.AddChild(_quitButton);

        // Initial Label States
        UpdateSeedTelemetry(_seedInput.Text);
        UpdateRenderDistLabel((int)_renderDistSlider.Value);
        UpdateCavernDensityLabel((float)_cavernDensitySlider.Value);
        UpdateWaterLevelLabel((int)_waterLevelSlider.Value);
    }

    private void OnSeedChanged(string newText)
    {
        UpdateSeedTelemetry(newText);
    }

    private void UpdateSeedTelemetry(string input)
    {
        ulong hashed = WorldConfig.HashSeed(input);
        _seedTelemetryLabel.Text = $"64-Bit Hash: 0x{hashed:X16} ({hashed})";
    }

    private void OnRandomSeedPressed()
    {
        var (seed, seedStr) = WorldConfig.GenerateRandomSeed();
        _seedInput.Text = seedStr;
        UpdateSeedTelemetry(seedStr);
    }

    private void UpdateRenderDistLabel(int dist)
    {
        int diameterMeters = dist * 2 * 16;
        _renderDistLabel.Text = $"Render Distance: {dist} Chunks (Active Area: {diameterMeters}m × {diameterMeters}m)";
    }

    private void UpdateCavernDensityLabel(float density)
    {
        _cavernDensityLabel.Text = $"Subterranean Cavern Scale: {density:F1}x";
    }

    private void UpdateWaterLevelLabel(int level)
    {
        _waterLevelLabel.Text = $"Sunken Sea Water Horizon: Y = {level}m";
    }

    private void OnLaunchPressed()
    {
        string seedStr = _seedInput.Text.Trim();
        ulong seed = WorldConfig.HashSeed(seedStr);

        var config = new WorldConfig(
            seed: seed,
            seedString: seedStr,
            renderDistanceChunks: (int)_renderDistSlider.Value,
            cavernDensity: (float)_cavernDensitySlider.Value,
            waterSeaLevelY: (int)_waterLevelSlider.Value,
            enableAtmosphere: true);

        GD.Print($"[Chimera.MainMenu] Launching world with seed '{seedStr}' (0x{seed:X16}), RenderDist={config.RenderDistanceChunks}, Creative={_isCreativeMode}, Camera={_startingCameraMode}");
        GameManager.LaunchWorld(GetTree(), config, _isCreativeMode, _startingCameraMode);
    }
}
