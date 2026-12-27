using Godot;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Pause menu: setup, refresh, pause and fullscreen.
/// </summary>
public partial class MainWorld
{
    private void SetupPauseMenu()
    {
        var pauseCanvas = new CanvasLayer
        {
            Name = "PauseCanvas",
            Layer = 100
        };

        var pauseControl = new Control
        {
            Name = "PauseMenu",
            Visible = false,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        pauseControl.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var overlay = new ColorRect
        {
            Color = new Color(0.02f, 0.03f, 0.06f, 0.88f),
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        overlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        pauseControl.AddChild(overlay);

        var center = new CenterContainer
        {
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        pauseControl.AddChild(center);

        var card = new PanelContainer();
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.11f, 0.16f, 0.98f),
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            ContentMarginLeft = 24,
            ContentMarginRight = 24,
            ContentMarginTop = 18,
            ContentMarginBottom = 18,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderColor = new Color(0.25f, 0.55f, 0.88f, 0.85f)
        };
        card.AddThemeStyleboxOverride("panel", style);
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 8);
        card.AddChild(vbox);

        var pauseTitle = new Label
        {
            Text = "⏸️ SIMULATION PAUSED & SETTINGS",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        pauseTitle.AddThemeFontSizeOverride("font_size", 20);
        pauseTitle.AddThemeColorOverride("font_color", new Color(0.9f, 0.95f, 1.0f));
        vbox.AddChild(pauseTitle);

        var seedInfo = new Label
        {
            Text = $"World Seed: {_config.SeedString} (0x{_config.Seed:X16}) | Render Dist: {_config.RenderDistanceChunks} Chunks",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        seedInfo.AddThemeFontSizeOverride("font_size", 11);
        seedInfo.AddThemeColorOverride("font_color", new Color(0.55f, 0.75f, 0.95f));
        vbox.AddChild(seedInfo);
        _pauseSeedInfoLabel = seedInfo;

        var tabContainer = new TabContainer
        {
            CustomMinimumSize = new Vector2(620, 370)
        };
        vbox.AddChild(tabContainer);

        // ==================== TAB 0: 🔊 Audio & Sound ====================
        var audioMargin = new MarginContainer
        {
            Name = "🔊 Audio & Sound"
        };
        audioMargin.AddThemeConstantOverride("margin_left", 14);
        audioMargin.AddThemeConstantOverride("margin_right", 14);
        audioMargin.AddThemeConstantOverride("margin_top", 12);
        audioMargin.AddThemeConstantOverride("margin_bottom", 12);
        tabContainer.AddChild(audioMargin);

        var audioVbox = new VBoxContainer();
        audioVbox.AddThemeConstantOverride("separation", 6);
        audioMargin.AddChild(audioVbox);

        // --- Master Audio ---
        var masterHeader = new Label { Text = "MASTER AUDIO" };
        masterHeader.AddThemeFontSizeOverride("font_size", 11);
        masterHeader.AddThemeColorOverride("font_color", new Color(0.4f, 0.85f, 1.0f));
        audioVbox.AddChild(masterHeader);

        var masterHbox = new HBoxContainer();
        masterHbox.AddThemeConstantOverride("separation", 10);
        audioVbox.AddChild(masterHbox);

        _pauseMasterLabel = new Label { Text = "Master Volume: 85%", CustomMinimumSize = new Vector2(220, 24) };
        _pauseMasterLabel.AddThemeFontSizeOverride("font_size", 12);
        masterHbox.AddChild(_pauseMasterLabel);

        _pauseMasterMuteBtn = new Button { Text = "🔊 Master: ON", CustomMinimumSize = new Vector2(160, 26) };
        _pauseMasterMuteBtn.AddThemeFontSizeOverride("font_size", 11);
        _pauseMasterMuteBtn.Pressed += () =>
        {
            GameSettings.MasterMuted = !GameSettings.MasterMuted;
            GameSettings.ApplyMasterAudio();
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        masterHbox.AddChild(_pauseMasterMuteBtn);

        _pauseMasterSlider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = 85, CustomMinimumSize = new Vector2(400, 16) };
        _pauseMasterSlider.ValueChanged += (val) =>
        {
            GameSettings.MasterVolumeLinear = (float)(val / 100.0);
            GameSettings.ApplyMasterAudio();
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        audioVbox.AddChild(_pauseMasterSlider);

        var sepA1 = new HSeparator();
        audioVbox.AddChild(sepA1);

        // --- Background Music ---
        var musicHeader = new Label { Text = "BACKGROUND MUSIC (Procedural Soundtrack & Custom Tracks)" };
        musicHeader.AddThemeFontSizeOverride("font_size", 11);
        musicHeader.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.3f));
        audioVbox.AddChild(musicHeader);

        var musicHbox = new HBoxContainer();
        musicHbox.AddThemeConstantOverride("separation", 8);
        audioVbox.AddChild(musicHbox);

        _pauseMusicLabel = new Label { Text = "Music Volume: 80%", CustomMinimumSize = new Vector2(180, 24) };
        _pauseMusicLabel.AddThemeFontSizeOverride("font_size", 12);
        musicHbox.AddChild(_pauseMusicLabel);

        _pauseMusicToggleBtn = new Button { Text = "♫ Music: ON (Click to Mute)", CustomMinimumSize = new Vector2(200, 26) };
        _pauseMusicToggleBtn.AddThemeFontSizeOverride("font_size", 11);
        _pauseMusicToggleBtn.Pressed += () =>
        {
            _musicManager?.ToggleMute();
            RefreshPauseMenuUi();
        };
        musicHbox.AddChild(_pauseMusicToggleBtn);

        var phraseBtn = new Button { Text = "⏭ Trigger Phrase Now", CustomMinimumSize = new Vector2(160, 26) };
        phraseBtn.AddThemeFontSizeOverride("font_size", 11);
        phraseBtn.Pressed += () =>
        {
            if (_musicManager != null)
            {
                if (_musicManager.CurrentMode == Audio.MusicSourceMode.CustomAudioTrack)
                {
                    _musicManager.PlayNextCustomTrack();
                }
                else
                {
                    _musicManager.TriggerPhraseNow();
                }
            }
            RefreshPauseMenuUi();
        };
        musicHbox.AddChild(phraseBtn);

        _pauseMusicSlider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = 80, CustomMinimumSize = new Vector2(400, 16) };
        _pauseMusicSlider.ValueChanged += (val) =>
        {
            _musicManager?.SetVolumeLinear((float)(val / 100.0));
            RefreshPauseMenuUi();
        };
        audioVbox.AddChild(_pauseMusicSlider);

        var musicOptionsHbox = new HBoxContainer();
        musicOptionsHbox.AddThemeConstantOverride("separation", 10);
        audioVbox.AddChild(musicOptionsHbox);

        _pauseMusicDroneBtn = new Button { Text = "🌊 Continuous Drone: ON", CustomMinimumSize = new Vector2(240, 24) };
        _pauseMusicDroneBtn.AddThemeFontSizeOverride("font_size", 10);
        _pauseMusicDroneBtn.Pressed += () =>
        {
            if (_musicManager != null)
            {
                _musicManager.ContinuousDroneEnabled = !_musicManager.ContinuousDroneEnabled;
                GameSettings.ContinuousDrone = _musicManager.ContinuousDroneEnabled;
                GameSettings.Save();
            }
            RefreshPauseMenuUi();
        };
        musicOptionsHbox.AddChild(_pauseMusicDroneBtn);

        _pauseMusicModeBtn = new Button { Text = "📻 Source: Procedural Ambient", CustomMinimumSize = new Vector2(240, 24) };
        _pauseMusicModeBtn.AddThemeFontSizeOverride("font_size", 10);
        _pauseMusicModeBtn.Pressed += () =>
        {
            if (_musicManager != null)
            {
                if (_musicManager.CurrentMode == Audio.MusicSourceMode.CustomAudioTrack)
                {
                    _musicManager.StartProceduralSynth();
                }
                else
                {
                    _musicManager.PlayNextCustomTrack();
                }
            }
            RefreshPauseMenuUi();
        };
        musicOptionsHbox.AddChild(_pauseMusicModeBtn);

        var sepA2 = new HSeparator();
        audioVbox.AddChild(sepA2);

        // --- Sound Effects ---
        var sfxHeader = new Label { Text = "SOUND EFFECTS (Mining Strikes, Crafting, Harvesting)" };
        sfxHeader.AddThemeFontSizeOverride("font_size", 11);
        sfxHeader.AddThemeColorOverride("font_color", new Color(1.0f, 0.65f, 0.35f));
        audioVbox.AddChild(sfxHeader);

        var sfxHbox = new HBoxContainer();
        sfxHbox.AddThemeConstantOverride("separation", 8);
        audioVbox.AddChild(sfxHbox);

        _pauseSfxLabel = new Label { Text = "Sound FX Volume: 85%", CustomMinimumSize = new Vector2(180, 24) };
        _pauseSfxLabel.AddThemeFontSizeOverride("font_size", 12);
        sfxHbox.AddChild(_pauseSfxLabel);

        _pauseSfxToggleBtn = new Button { Text = "🔔 Sound FX: ON", CustomMinimumSize = new Vector2(160, 26) };
        _pauseSfxToggleBtn.AddThemeFontSizeOverride("font_size", 11);
        _pauseSfxToggleBtn.Pressed += () =>
        {
            GameSettings.SfxMuted = !GameSettings.SfxMuted;
            UpdateSfxVolumes();
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        sfxHbox.AddChild(_pauseSfxToggleBtn);

        var testSfxBtn = new Button { Text = "🔨 Test Strike SFX", CustomMinimumSize = new Vector2(160, 26) };
        testSfxBtn.AddThemeFontSizeOverride("font_size", 11);
        testSfxBtn.Pressed += () =>
        {
            _placementAudioPlayer?.Play();
        };
        sfxHbox.AddChild(testSfxBtn);

        _pauseSfxSlider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = 85, CustomMinimumSize = new Vector2(400, 16) };
        _pauseSfxSlider.ValueChanged += (val) =>
        {
            GameSettings.SfxVolumeLinear = (float)(val / 100.0);
            UpdateSfxVolumes();
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        audioVbox.AddChild(_pauseSfxSlider);

        var sepA3 = new HSeparator();
        audioVbox.AddChild(sepA3);

        // --- Cavern Rumble ---
        _pauseRumbleLabel = new Label { Text = "Cavern Rumble Volume: 65%", CustomMinimumSize = new Vector2(220, 20) };
        _pauseRumbleLabel.AddThemeFontSizeOverride("font_size", 11);
        _pauseRumbleLabel.AddThemeColorOverride("font_color", new Color(0.8f, 0.55f, 0.95f));
        audioVbox.AddChild(_pauseRumbleLabel);

        _pauseRumbleSlider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = 65, CustomMinimumSize = new Vector2(400, 16) };
        _pauseRumbleSlider.ValueChanged += (val) =>
        {
            GameSettings.RumbleVolumeLinear = (float)(val / 100.0);
            UpdateSfxVolumes();
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        audioVbox.AddChild(_pauseRumbleSlider);

        // ==================== TAB 1: 🖥️ Graphics & View ====================
        var gfxMargin = new MarginContainer { Name = "🖥️ Graphics & View" };
        gfxMargin.AddThemeConstantOverride("margin_left", 14);
        gfxMargin.AddThemeConstantOverride("margin_right", 14);
        gfxMargin.AddThemeConstantOverride("margin_top", 14);
        gfxMargin.AddThemeConstantOverride("margin_bottom", 14);
        tabContainer.AddChild(gfxMargin);

        var gfxVbox = new VBoxContainer();
        gfxVbox.AddThemeConstantOverride("separation", 10);
        gfxMargin.AddChild(gfxVbox);

        _pauseRenderDistLabel = new Label { Text = "Render Distance: 8 Chunks (256m active diameter)" };
        _pauseRenderDistLabel.AddThemeFontSizeOverride("font_size", 12);
        gfxVbox.AddChild(_pauseRenderDistLabel);

        _pauseRenderDistSlider = new HSlider { MinValue = 4, MaxValue = 16, Step = 1, Value = 8, CustomMinimumSize = new Vector2(400, 18) };
        _pauseRenderDistSlider.ValueChanged += (val) =>
        {
            int rd = (int)val;
            _config = new WorldConfig(_config.Seed, _config.SeedString, rd, _config.CavernDensity, _config.WaterSeaLevelY, _config.EnableAtmosphere);
            GameSettings.RenderDistanceChunks = rd;
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        gfxVbox.AddChild(_pauseRenderDistSlider);

        var sepG1 = new HSeparator();
        gfxVbox.AddChild(sepG1);

        _pauseMesherBtn = new Button { Text = "🧱 Mesher: Blocky Greedy (Click to switch to Smooth)", CustomMinimumSize = new Vector2(380, 32) };
        _pauseMesherBtn.AddThemeFontSizeOverride("font_size", 12);
        _pauseMesherBtn.Pressed += () =>
        {
            SwitchToMesher(!_initialMesherSmooth);
            RefreshPauseMenuUi();
        };
        gfxVbox.AddChild(_pauseMesherBtn);

        _pauseFullscreenBtn = new Button { Text = "🖥️ Window Mode: Windowed (Click for Fullscreen)", CustomMinimumSize = new Vector2(380, 32) };
        _pauseFullscreenBtn.AddThemeFontSizeOverride("font_size", 12);
        _pauseFullscreenBtn.Pressed += () =>
        {
            ToggleFullscreen();
            RefreshPauseMenuUi();
        };
        gfxVbox.AddChild(_pauseFullscreenBtn);

        // ==================== TAB 2: 🎮 World & Teleport ====================
        var worldMargin = new MarginContainer { Name = "🎮 World & Teleport" };
        worldMargin.AddThemeConstantOverride("margin_left", 14);
        worldMargin.AddThemeConstantOverride("margin_right", 14);
        worldMargin.AddThemeConstantOverride("margin_top", 14);
        worldMargin.AddThemeConstantOverride("margin_bottom", 14);
        tabContainer.AddChild(worldMargin);

        var worldVbox = new VBoxContainer();
        worldVbox.AddThemeConstantOverride("separation", 10);
        worldMargin.AddChild(worldVbox);

        _pauseCameraModeBtn = new Button { Text = "👤 Camera: Hero First-Person [V]", CustomMinimumSize = new Vector2(380, 32) };
        _pauseCameraModeBtn.AddThemeFontSizeOverride("font_size", 12);
        _pauseCameraModeBtn.Pressed += () =>
        {
            _cameraController?.CycleMode();
            RefreshPauseMenuUi();
        };
        worldVbox.AddChild(_pauseCameraModeBtn);

        var shelterBtn = new Button { Text = "🏰 Return to Surface Colony Shelter", CustomMinimumSize = new Vector2(380, 32) };
        shelterBtn.AddThemeFontSizeOverride("font_size", 12);
        shelterBtn.Pressed += () =>
        {
            _cameraController?.SetHeroPosition(_shelterCenterPos + new Vector3(0, 1.2f, 0));
            TogglePause();
        };
        worldVbox.AddChild(shelterBtn);

        var navBtn = new Button { Text = "🗺️ Open Scenario Navigator Modal [F4]", CustomMinimumSize = new Vector2(380, 32) };
        navBtn.AddThemeFontSizeOverride("font_size", 12);
        navBtn.Pressed += () =>
        {
            TogglePause();
            _scenarioNavigator?.Open();
        };
        worldVbox.AddChild(navBtn);

        var mpBtn = new Button { Text = "🌐 Multiplayer & Portals [F7]", CustomMinimumSize = new Vector2(380, 32) };
        mpBtn.AddThemeFontSizeOverride("font_size", 12);
        mpBtn.Pressed += () =>
        {
            TogglePause();
            ToggleMultiplayerPortalModal();
        };
        worldVbox.AddChild(mpBtn);

        // ==================== TAB 3: ⌨️ Controls Guide ====================
        var guideMargin = new MarginContainer { Name = "⌨️ Controls Guide" };
        guideMargin.AddThemeConstantOverride("margin_left", 14);
        guideMargin.AddThemeConstantOverride("margin_right", 14);
        guideMargin.AddThemeConstantOverride("margin_top", 12);
        guideMargin.AddThemeConstantOverride("margin_bottom", 12);
        tabContainer.AddChild(guideMargin);

        var guideVbox = new VBoxContainer();
        guideVbox.AddThemeConstantOverride("separation", 6);
        guideMargin.AddChild(guideVbox);

        void AddGuideRow(string action, string keys)
        {
            var row = new HBoxContainer();
            var actionLbl = new Label { Text = action, CustomMinimumSize = new Vector2(180, 20) };
            actionLbl.AddThemeFontSizeOverride("font_size", 11);
            actionLbl.AddThemeColorOverride("font_color", new Color(0.7f, 0.85f, 1.0f));
            row.AddChild(actionLbl);

            var keyLbl = new Label { Text = keys, CustomMinimumSize = new Vector2(380, 20) };
            keyLbl.AddThemeFontSizeOverride("font_size", 11);
            keyLbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.95f));
            row.AddChild(keyLbl);

            guideVbox.AddChild(row);
        }

        AddGuideRow("Move / Pan View:", "W / A / S / D");
        AddGuideRow("Jump / Sprint / Crouch:", "Space / Shift / Ctrl");
        AddGuideRow("Mine / Strike Tool:", "Left-Click (Universal Kinetic Striker)");
        AddGuideRow("Place / Plant / Interact:", "Right-Click (Hold material or seed)");
        AddGuideRow("Toggle Camera Perspective:", "V or F5 (Hero First-Person ↔ Commander Orbit)");
        AddGuideRow("Arcane Spellcrafting Hotbar:", "Q (Toggle continuous slider magic hotbar)");
        AddGuideRow("Inventory / Creative Palette:", "E (Colony storage & crafting inventory)");
        AddGuideRow("Diagnostic Telemetry HUD:", "F3 (Toggle 60Hz profiling HUD)");
        AddGuideRow("Scenario Navigator Modal:", "F4 (Browse 44+ interactive testbeds)");
        AddGuideRow("Multiplayer & Portals:", "F7 or /multiplayer (Host, Join & Friends Roster)");
        AddGuideRow("Command Chat Console:", "T or / (Commands: /music, /sound, /volume, /phrase, etc.)");
        AddGuideRow("Pause & Options Menu:", "Esc (Simulation pause, Audio, Graphics, Controls)");

        // --- Bottom Action Row ---
        var sepBottom = new HSeparator();
        vbox.AddChild(sepBottom);

        var btnHbox = new HBoxContainer();
        btnHbox.AddThemeConstantOverride("separation", 14);
        btnHbox.Alignment = BoxContainer.AlignmentMode.Center;
        vbox.AddChild(btnHbox);

        var resumeBtn = new Button { Text = "▶ Resume Simulation [Esc]", CustomMinimumSize = new Vector2(210, 38), MouseFilter = Control.MouseFilterEnum.Stop };
        resumeBtn.AddThemeFontSizeOverride("font_size", 12);
        resumeBtn.Pressed += TogglePause;
        btnHbox.AddChild(resumeBtn);

        var returnBtn = new Button { Text = "🏠 Return to Main Menu", CustomMinimumSize = new Vector2(190, 38), MouseFilter = Control.MouseFilterEnum.Stop };
        returnBtn.AddThemeFontSizeOverride("font_size", 12);
        returnBtn.Pressed += () => GameManager.ReturnToMainMenu(GetTree());
        btnHbox.AddChild(returnBtn);

        var quitBtn = new Button { Text = "❌ Exit to Desktop", CustomMinimumSize = new Vector2(150, 38), MouseFilter = Control.MouseFilterEnum.Stop };
        quitBtn.AddThemeFontSizeOverride("font_size", 12);
        quitBtn.Pressed += () => GetTree().Quit();
        btnHbox.AddChild(quitBtn);

        pauseCanvas.AddChild(pauseControl);
        AddChild(pauseCanvas);
        _pauseMenu = pauseControl;
    }

    private void RefreshPauseMenuUi()
    {
        GameSettings.Load();
        if (_pauseSeedInfoLabel != null)
        {
            _pauseSeedInfoLabel.Text = $"World Seed: {_config.SeedString} (0x{_config.Seed:X16}) | Render Dist: {_config.RenderDistanceChunks} Chunks ({_config.RenderDistanceChunks * 32}m diameter)\nActive Streamed Chunks: {_streamer?.LoadedCount ?? 0} | Resident Chunks: {_voxelWorld?.ChunkCount ?? 0}";
        }

        // Master Audio
        if (_pauseMasterLabel != null) _pauseMasterLabel.Text = $"Master Volume: {(GameSettings.MasterMuted ? "MUTED" : $"{GameSettings.MasterVolumeLinear * 100:F0}%")}";
        if (_pauseMasterSlider != null) _pauseMasterSlider.SetValueNoSignal(GameSettings.MasterVolumeLinear * 100);
        if (_pauseMasterMuteBtn != null) _pauseMasterMuteBtn.Text = GameSettings.MasterMuted ? "🔇 Master: MUTED" : "🔊 Master: ON";

        // Music
        float musicLin = _musicManager?.VolumeLinear ?? GameSettings.MusicVolumeLinear;
        bool musicMuted = _musicManager?.IsMuted ?? GameSettings.MusicMuted;
        if (_pauseMusicLabel != null) _pauseMusicLabel.Text = $"Music Volume: {(musicMuted ? "MUTED" : $"{musicLin * 100:F0}%")}";
        if (_pauseMusicSlider != null) _pauseMusicSlider.SetValueNoSignal(musicLin * 100);
        if (_pauseMusicToggleBtn != null) _pauseMusicToggleBtn.Text = musicMuted ? "♫ Music: MUTED (Click to Turn ON)" : "♫ Music: ON (Click to Mute)";
        if (_pauseMusicDroneBtn != null) _pauseMusicDroneBtn.Text = (_musicManager?.ContinuousDroneEnabled ?? GameSettings.ContinuousDrone) ? "🌊 Continuous Drone: ON" : "🌊 Continuous Drone: OFF";
        if (_pauseMusicModeBtn != null) _pauseMusicModeBtn.Text = _musicManager?.CurrentMode == Audio.MusicSourceMode.CustomAudioTrack ? "📻 Source: Custom Track" : "📻 Source: Procedural Ambient";

        // SFX
        if (_pauseSfxLabel != null) _pauseSfxLabel.Text = $"Sound FX Volume: {(GameSettings.SfxMuted ? "MUTED" : $"{GameSettings.SfxVolumeLinear * 100:F0}%")}";
        if (_pauseSfxSlider != null) _pauseSfxSlider.SetValueNoSignal(GameSettings.SfxVolumeLinear * 100);
        if (_pauseSfxToggleBtn != null) _pauseSfxToggleBtn.Text = GameSettings.SfxMuted ? "🔕 Sound FX: MUTED" : "🔔 Sound FX: ON";

        // Rumble
        if (_pauseRumbleLabel != null) _pauseRumbleLabel.Text = $"Cavern Rumble Volume: {GameSettings.RumbleVolumeLinear * 100:F0}%";
        if (_pauseRumbleSlider != null) _pauseRumbleSlider.SetValueNoSignal(GameSettings.RumbleVolumeLinear * 100);

        // Graphics
        if (_pauseRenderDistLabel != null) _pauseRenderDistLabel.Text = $"Render Distance: {_config.RenderDistanceChunks} Chunks ({_config.RenderDistanceChunks * 32}m active diameter)";
        if (_pauseRenderDistSlider != null) _pauseRenderDistSlider.SetValueNoSignal(_config.RenderDistanceChunks);
        if (_pauseMesherBtn != null) _pauseMesherBtn.Text = _initialMesherSmooth ? "🌐 Mesher: Smooth (Dual Contouring)" : "🧱 Mesher: Blocky (Greedy Voxel)";
        if (_pauseFullscreenBtn != null) _pauseFullscreenBtn.Text = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen ? "🖥️ Window Mode: Fullscreen" : "🖥️ Window Mode: Windowed";
        if (_pauseCameraModeBtn != null) _pauseCameraModeBtn.Text = _cameraController?.Mode == CameraMode.HeroFirstPerson ? "👤 Camera: Hero First-Person [V]" : "🛰️ Camera: Commander Orbit [V]";
    }

    private void ToggleFullscreen()
    {
        var currentMode = DisplayServer.WindowGetMode();
        if (currentMode == DisplayServer.WindowMode.Fullscreen || currentMode == DisplayServer.WindowMode.ExclusiveFullscreen)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            GameSettings.IsFullscreen = false;
        }
        else
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            GameSettings.IsFullscreen = true;
        }
        GameSettings.Save();
    }

    private void TogglePause()
    {
        _isPaused = !_isPaused;
        if (_pauseMenu != null)
        {
            _pauseMenu.Visible = _isPaused;
            if (_isPaused)
            {
                RefreshPauseMenuUi();
            }
        }
        if (_weatherParticles != null)
        {
            _weatherParticles.SpeedScale = _isPaused ? 0.0f : 1.0f;
        }
        if (_cameraController != null)
        {
            _cameraController.IsUiModalOpen = _isPaused || (_creativeMenu?.IsOpen ?? false) || (_heroInventoryMenu?.IsOpen ?? false);
            if (_isPaused)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            else if (_cameraController.Mode != CameraMode.CommanderOrbit)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
        }
    }
}
