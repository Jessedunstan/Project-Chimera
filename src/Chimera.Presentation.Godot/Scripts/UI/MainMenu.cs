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
    private Button _quitButton = null!;
    private Label _seedTelemetryLabel = null!;

    private bool _isCreativeMode = false;
    private CameraMode _startingCameraMode = CameraMode.HeroFirstPerson;

    public override void _Ready()
    {
        if (CheckCommandLineDirectLaunch())
        {
            return;
        }

        Input.MouseMode = Input.MouseModeEnum.Visible;
        // Snug window sizing: prevent window from wasting screen room over desktop
        DisplayServer.WindowSetSize(new Vector2I(460, 590));
        BuildUiProgrammatically();
    }

    private bool CheckCommandLineDirectLaunch()
    {
        string[] userArgs = OS.GetCmdlineUserArgs();
        string[] allArgs = OS.GetCmdlineArgs();
        string[] combined = new string[userArgs.Length + allArgs.Length];
        userArgs.CopyTo(combined, 0);
        allArgs.CopyTo(combined, userArgs.Length);

        string? targetSeed = null;
        bool isCreative = false;
        CameraMode cameraMode = CameraMode.HeroFirstPerson;
        int renderDist = 8;

        for (int i = 0; i < combined.Length; i++)
        {
            string arg = combined[i];
            if ((arg.Equals("--seed", StringComparison.OrdinalIgnoreCase) || arg.Equals("-s", StringComparison.OrdinalIgnoreCase)) && i + 1 < combined.Length)
            {
                targetSeed = combined[i + 1].Trim();
            }
            else if (arg.StartsWith("--seed=", StringComparison.OrdinalIgnoreCase))
            {
                targetSeed = arg["--seed=".Length..].Trim();
            }
            else if (arg.Equals("--creative", StringComparison.OrdinalIgnoreCase))
            {
                isCreative = true;
            }
            else if (arg.Equals("--orbit", StringComparison.OrdinalIgnoreCase))
            {
                cameraMode = CameraMode.CommanderOrbit;
            }
            else if (arg.StartsWith("--render-dist=", StringComparison.OrdinalIgnoreCase) && int.TryParse(arg["--render-dist=".Length..], out int rd))
            {
                renderDist = rd;
            }
        }

        if (!string.IsNullOrWhiteSpace(targetSeed))
        {
            ulong seed = WorldConfig.HashSeed(targetSeed);
            var config = new WorldConfig(
                seed: seed,
                seedString: targetSeed,
                renderDistanceChunks: renderDist,
                enableAtmosphere: true);

            GD.Print($"[Chimera.CommandLine] Direct-launching isolated test world with seed '{targetSeed}' (0x{seed:X16}).");
            DisplayServer.WindowSetSize(new Vector2I(1280, 720));
            Callable.From(() => GameManager.LaunchWorld(GetTree(), config, isCreative, cameraMode)).CallDeferred();
            return true;
        }

        return false;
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
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderColor = new Color(0.25f, 0.45f, 0.75f, 0.8f)
        };
        card.AddThemeStyleboxOverride("panel", cardStyle);
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 5);
        card.AddChild(vbox);

        // Title
        var title = new Label
        {
            Text = "PROJECT CHIMERA",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 20);
        title.AddThemeColorOverride("font_color", new Color(0.92f, 0.95f, 1.0f));
        vbox.AddChild(title);

        var subtitle = new Label
        {
            Text = "Infinite 3D Voxel Engine & Multi-Domain Ecosystem Simulation",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        subtitle.AddThemeFontSizeOverride("font_size", 11);
        subtitle.AddThemeColorOverride("font_color", new Color(0.55f, 0.65f, 0.80f));
        vbox.AddChild(subtitle);

        var separator1 = new HSeparator();
        vbox.AddChild(separator1);

        // --- Seed Input Row ---
        var seedHeader = new Label { Text = "World Seed (Text, Numbers or Name):" };
        seedHeader.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(seedHeader);

        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 6);
        vbox.AddChild(seedRow);

        _seedInput = new LineEdit
        {
            Text = "Chimera-Genesis",
            CustomMinimumSize = new Vector2(182, 28)
        };
        _seedInput.TextChanged += OnSeedChanged;
        _seedInput.TextSubmitted += (_) => OnLaunchPressed();
        seedRow.AddChild(_seedInput);

        _randomSeedButton = new Button
        {
            Text = "🎲 Randomize",
            CustomMinimumSize = new Vector2(92, 28)
        };
        _randomSeedButton.Pressed += OnRandomSeedPressed;
        seedRow.AddChild(_randomSeedButton);

        _seedTelemetryLabel = new Label();
        _seedTelemetryLabel.AddThemeFontSizeOverride("font_size", 10);
        _seedTelemetryLabel.AddThemeColorOverride("font_color", new Color(0.4f, 0.8f, 0.5f));
        vbox.AddChild(_seedTelemetryLabel);

        // --- Render Distance Slider ---
        _renderDistLabel = new Label();
        _renderDistLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_renderDistLabel);

        _renderDistSlider = new HSlider
        {
            MinValue = 4,
            MaxValue = 12,
            Step = 1,
            Value = 8,
            CustomMinimumSize = new Vector2(280, 16)
        };
        _renderDistSlider.ValueChanged += (val) => UpdateRenderDistLabel((int)val);
        vbox.AddChild(_renderDistSlider);

        // --- Cavern Density Slider ---
        _cavernDensityLabel = new Label();
        _cavernDensityLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_cavernDensityLabel);

        _cavernDensitySlider = new HSlider
        {
            MinValue = 0.5,
            MaxValue = 2.0,
            Step = 0.1,
            Value = 1.0,
            CustomMinimumSize = new Vector2(280, 16)
        };
        _cavernDensitySlider.ValueChanged += (val) => UpdateCavernDensityLabel((float)val);
        vbox.AddChild(_cavernDensitySlider);

        // --- Water Level Slider ---
        _waterLevelLabel = new Label();
        _waterLevelLabel.AddThemeFontSizeOverride("font_size", 11);
        vbox.AddChild(_waterLevelLabel);

        _waterLevelSlider = new HSlider
        {
            MinValue = 30,
            MaxValue = 70,
            Step = 1,
            Value = 56,
            CustomMinimumSize = new Vector2(280, 16)
        };
        _waterLevelSlider.ValueChanged += (val) => UpdateWaterLevelLabel((int)val);
        vbox.AddChild(_waterLevelSlider);

        var separator2 = new HSeparator();
        vbox.AddChild(separator2);

        // --- Game Mode & Starting Perspective Toggles ---
        _gameModeButton = new Button
        {
            Text = "🎮 Mode: Survival (60Hz Physics & DF/RimWorld Mechanics)",
            CustomMinimumSize = new Vector2(280, 28)
        };
        _gameModeButton.AddThemeFontSizeOverride("font_size", 11);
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
            CustomMinimumSize = new Vector2(280, 28)
        };
        _cameraModeButton.AddThemeFontSizeOverride("font_size", 11);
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

        // --- Audio Music Quick Toggle ---
        GameSettings.Load();
        var musicBtn = new Button
        {
            Text = GameSettings.MusicMuted ? "♫ Music: MUTED (Click to Turn On)" : $"♫ Music: ON ({GameSettings.MusicVolumeLinear * 100:F0}%)",
            CustomMinimumSize = new Vector2(280, 26)
        };
        musicBtn.AddThemeFontSizeOverride("font_size", 11);
        musicBtn.Pressed += () =>
        {
            GameSettings.MusicMuted = !GameSettings.MusicMuted;
            GameSettings.Save();
            musicBtn.Text = GameSettings.MusicMuted ? "♫ Music: MUTED (Click to Turn On)" : $"♫ Music: ON ({GameSettings.MusicVolumeLinear * 100:F0}%)";
        };
        vbox.AddChild(musicBtn);

        var separator3 = new HSeparator();
        vbox.AddChild(separator3);

        // --- Action Buttons ---
        _launchButton = new Button
        {
            Text = "🚀 LAUNCH WORLD",
            CustomMinimumSize = new Vector2(280, 32)
        };
        _launchButton.AddThemeFontSizeOverride("font_size", 14);
        _launchButton.Pressed += OnLaunchPressed;
        vbox.AddChild(_launchButton);

        _quitButton = new Button
        {
            Text = "Exit to Desktop",
            CustomMinimumSize = new Vector2(280, 26)
        };
        _quitButton.AddThemeFontSizeOverride("font_size", 11);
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
        // Restore standard game window dimensions upon entering 3D simulation
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));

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
